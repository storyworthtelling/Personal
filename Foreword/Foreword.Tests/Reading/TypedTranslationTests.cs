using System.Net;
using System.Text;
using System.Text.Json;
using Codex.Domain.Books;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The owner's handwritten translation as text: what Claude is shown, what it says, and what the owner puts right.</summary>
public sealed class TypedTranslationTests
{
    private const int Ruth = 7;
    private static readonly DateOnly Day = new(2031, 3, 3);

    private readonly Dictionary<int, Drive> drives = [];
    private readonly Reader reader = new();
    private readonly Said log = new();

    private sealed class Drive : IDriveTextFile
    {
        public string? Content { get; set; }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Content);

        public Task WriteAsync(string content, CancellationToken cancellationToken)
        {
            Content = content;
            return Task.CompletedTask;
        }
    }

    private sealed class Reader : ITranslationReader
    {
        public List<IReadOnlyList<HandwrittenVerse>> Asked { get; } = [];

        public Func<HandwrittenVerse, TypedWords?> Says { get; set; } = verse => new TypedWords($"Typed {verse.Place}", []);

        public Action? Meanwhile { get; set; }

        public bool IsReady { get; set; } = true;

        public Exception? Fails { get; set; }

        public Task<IReadOnlyDictionary<int, TypedWords>> ReadAsync(IReadOnlyList<HandwrittenVerse> verses, CancellationToken cancellationToken)
        {
            Asked.Add(verses);
            Meanwhile?.Invoke();
            return Fails is not null ? throw Fails : Task.FromResult<IReadOnlyDictionary<int, TypedWords>>(
                verses.Select((verse, at) => (at, Said: Says(verse))).Where(each => each.Said is not null).ToDictionary(each => each.at, each => each.Said!));
        }
    }

    private sealed class Said : ILogger<TranslationTyping>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }

    private DriveTranslations Kept() => new(book => drives.TryGetValue(book, out var held) ? held : drives[book] = new Drive(), () => "one passphrase");

    private TranslationTyping Typing() => new(Kept(), reader, log);

    private async Task<IReadOnlyList<VerseTranslation>> Verses() => (await Kept().LoadAsync(Ruth, default)).Verses;

    private static PenStroke Line(float left = 3) => new([new PenPoint(left, 4), new PenPoint(left + 47, 14)], 1.5f, 0x112233, false);

    private static VerseInk Ink(int chapter, int verse, DateOnly? date = null, params PenStroke[] strokes) => new(Ruth, chapter, verse, date ?? Day, strokes.Length > 0 ? strokes : [Line()]);

    private static VerseTranslation Verse(int number, TypedVerse? typed = null, bool notFinished = false, int chapter = 1, int strokes = 1) =>
        new(chapter, number, [Ink(chapter, number, Day, [.. Enumerable.Range(0, strokes).Select(at => Line(at * 60))])], notFinished) { Typed = typed };

    private static TranslationChapter Chapter(int verses, params VerseTranslation[] written) =>
        new(new InterlinearChapter(0, 1, [.. Enumerable.Range(1, verses).Select(verse => new InterlinearVerse(verse, [new InterlinearWord("א", "a", "one", "א", "")], []))]), written);

    private static TypedVerse Typed(string words, params WordSpan[] unsure) => new(words, unsure, 1);

    // What Claude says.

    [Fact]
    public void AWordItIsntSureOfComesMarkedAndTheMarksAreTakenOff()
    {
        var read = TranslationReading.Parse("""Here it is: {"verses":[{"picture":1,"words":"God called the dark [[might]] and  \n [[it was so]]."},{"picture":2,"words":""}]}""", 2);

        Assert.Equal("God called the dark might and it was so.", read[0].Words);
        Assert.Equal([new WordSpan(20, 5), new WordSpan(30, 9)], read[0].Unsure);
        Assert.Equal("", read[1].Words);
    }

    [Theory]
    [InlineData("I can’t read this.")]
    [InlineData("""{"verses":[{"picture":1,"words":"cut""")]
    [InlineData("""{"verses":"none"}""")]
    [InlineData("""{"verses":[3,{"picture":"x","words":"a"},{"picture":9,"words":"a"},{"picture":1}]}""")]
    public void AnythingElseIsNoReading(string reply) => Assert.Empty(TranslationReading.Parse(reply, 2));

    [Fact]
    public void ItIsToldToWriteWhatIsThereAndWhatTheOwnerPutRight()
    {
        Assert.Contains("never correct", TranslationReading.Instruction, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Picture 1: Ruth 1:5", TranslationReading.Ask(1, new HandwrittenVerse("Ruth 1:5", [], null)));
        Assert.Contains("She went home.", TranslationReading.Ask(2, new HandwrittenVerse("Ruth 1:6", [], "She went home.")));
    }

    // The owner's own changes.

    [Fact]
    public void TypingKeepsTheWordsStillToCheckAndLetsGoOfTheOneChanged()
    {
        var verse = Typed("God called the dark might and sat there.", new WordSpan(20, 5), new WordSpan(30, 3));

        var typed = verse.Retyped("God called the dark night and sat there.");
        Assert.Equal([new WordSpan(30, 3)], typed.Unsure);
        Assert.True(typed.ByHand);

        Assert.Equal([new WordSpan(20, 5), new WordSpan(36, 3)], verse.Retyped("God called the dark might and there sat there.").Unsure);
        Assert.Empty(typed.Checked().Unsure);
        Assert.Same(verse, verse.Retyped(verse.Words));
        Assert.DoesNotContain("God", verse.ToString());
    }

    [Fact]
    public void AVerseIsReadOnceUntilMoreIsWrittenOnIt()
    {
        Assert.False(Verse(1).IsRead);
        Assert.True(Verse(1, Typed("In the days")).IsRead);
        Assert.False(Verse(1, Typed("In the days"), strokes: 2).IsRead);
    }

    // The file in Drive.

    [Fact]
    public async Task TheWordsAreKeptInTheSealedFileWithTheInk()
    {
        await Kept().KeepAsync([Ink(1, 1), Ink(1, 2)], default);
        await Kept().ChangeAsync(Ruth, verse => verse.Verse == 1 ? verse with { NotFinished = true, Typed = Typed("In the days", new WordSpan(7, 4)).Retyped("In the old days") } : verse, default);

        var verses = await Verses();
        Assert.Equal(("In the old days", 1, true, true), (verses[0].Typed!.Words, verses[0].Typed!.Strokes, verses[0].Typed!.ByHand, verses[0].NotFinished));
        Assert.Equal([new WordSpan(11, 4)], verses[0].Typed!.Unsure);
        Assert.Null(verses[1].Typed);
        Assert.DoesNotContain("days", drives[Ruth].Content);

        // More ink changes nothing that was typed.
        await Kept().KeepAsync([Ink(1, 1, Day.AddDays(1), Line(90))], default);
        Assert.Equal("In the old days", (await Verses())[0].Typed!.Words);
    }

    [Fact]
    public void AFileFromBeforeTheWordsStillOpens()
    {
        var verse = Assert.Single(TranslationsCodec.Read("""{"v":1,"book":7,"verses":[{"chapter":1,"number":3,"notFinished":false,"days":[]}]}"""));
        Assert.Null(verse.Typed);
        Assert.True(TranslationsCodec.IsNewer("""{"v":3,"book":7,"verses":[]}"""));
        Assert.Contains("\"v\":2", TranslationsCodec.Write(Ruth, [verse]));
    }

    // The run.

    [Fact]
    public async Task EachVerseIsReadOnceAndAgainOnlyWhenItIsWrittenOn()
    {
        await Kept().KeepAsync([Ink(1, 1), Ink(1, 2)], default);
        reader.Says = verse => new TypedWords($"Typed {verse.Place}", verse.Place.EndsWith('2') ? [new WordSpan(0, 5)] : []);

        Assert.Equal(2, await Typing().ReadAsync(Ruth, default));
        Assert.Equal(0, await Typing().ReadAsync(Ruth, default));
        Assert.Equal(["Ruth 1:1", "Ruth 1:2"], Assert.Single(reader.Asked).Select(verse => verse.Place));
        Assert.Equal(["Typed Ruth 1:1", "Typed Ruth 1:2"], (await Verses()).Select(verse => verse.Typed!.Words));

        await Kept().KeepAsync([Ink(1, 2, Day.AddDays(1), Line(90))], default);
        Assert.Equal(1, await Typing().ReadAsync(Ruth, default));
        Assert.Null(reader.Asked[1].Single().Corrected);
        Assert.Contains("TRANSLATION READ 2 verses, 1 to check", log.Lines);
        Assert.DoesNotContain(log.Lines, line => line.Contains("Ruth") || line.Contains("Typed"));
    }

    [Fact]
    public async Task WhatTheOwnerPutRightIsSentWithNewWritingAndNeverWrittenOverMeanwhile()
    {
        await Kept().KeepAsync([Ink(1, 1)], default);
        await Typing().ReadAsync(Ruth, default);
        await Kept().ChangeAsync(Ruth, verse => verse with { Typed = verse.Typed!.Retyped("Put right") }, default);
        await Kept().KeepAsync([Ink(1, 1, Day.AddDays(1), Line(90))], default);

        // Typed again on the phone while Claude was reading.
        reader.Meanwhile = () => Kept().ChangeAsync(Ruth, verse => verse with { Typed = verse.Typed!.Retyped("Put right twice") }, default).GetAwaiter().GetResult();
        await Typing().ReadAsync(Ruth, default);
        Assert.Equal("Put right", reader.Asked[1].Single().Corrected);
        Assert.Equal("Put right twice", Assert.Single(await Verses()).Typed!.Words);
    }

    [Fact]
    public async Task ALongChapterIsReadAFewVersesAtATimeAndKeepsWhatCameBack()
    {
        await Kept().KeepAsync([.. Enumerable.Range(1, TranslationTyping.AtATime + 2).Select(verse => Ink(1, verse))], default);
        reader.Meanwhile = () => reader.Fails = reader.Asked.Count > 1 ? new HttpRequestException("no network") : null;

        await Assert.ThrowsAsync<HttpRequestException>(() => Typing().ReadAsync(Ruth, default));
        Assert.Equal([TranslationTyping.AtATime, 2], reader.Asked.Select(asked => asked.Count));
        Assert.Equal(TranslationTyping.AtATime, (await Verses()).Count(verse => verse.IsRead));
    }

    [Fact]
    public async Task AVerseLeftOutOfTheReplyIsAskedForAgainAndNoKeyAsksNothing()
    {
        await Kept().KeepAsync([Ink(1, 1), Ink(1, 2)], default);
        reader.IsReady = false;
        Assert.Equal(0, await Typing().ReadAsync(Ruth, default));
        Assert.Empty(reader.Asked);

        reader.IsReady = true;
        reader.Says = verse => verse.Place.EndsWith('1') ? new TypedWords("One", []) : null;
        Assert.Equal(1, await Typing().ReadAsync(Ruth, default));
        Assert.Equal([true, false], (await Verses()).Select(verse => verse.IsRead));
    }

    // What is sent.

    [Fact]
    public void ThePictureIsTheVersesInkAloneOnWhite()
    {
        using var picture = SKBitmap.Decode(TranslationPictures.Of(Verse(1)));

        Assert.InRange(picture.Width, 150, 400);
        Assert.True(picture.Height < picture.Width);
        Assert.Equal(SKColors.White, picture.GetPixel(1, 1));
        Assert.Contains(picture.Pixels, pixel => pixel.Red < 60);
        using var wide = SKBitmap.Decode(TranslationPictures.Of(Verse(1, strokes: 9)));
        Assert.True(wide.Width <= TranslationPictures.LongestSide);
    }

    private sealed class Web(string reply, string stop = "end_turn") : HttpMessageHandler
    {
        public string Sent { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = reply } }, stop_reason = stop }), Encoding.UTF8, "application/json"),
            };
        }
    }

    private static ClaudeTranslationReader Claude(Web web, string key = "test-key") => new(new HttpClient(web), Options.Create(new AnthropicOptions { ApiKey = key }));

    [Fact]
    public async Task EachPictureGoesAfterItsOwnName()
    {
        var web = new Web("""{"verses":[{"picture":1,"words":"One."},{"picture":2,"words":"Two."}]}""");
        var read = await Claude(web).ReadAsync([new HandwrittenVerse("Ruth 1:1", [1, 2], null), new HandwrittenVerse("Ruth 1:2", [3, 4], null)], default);

        Assert.Equal(["One.", "Two."], read.OrderBy(each => each.Key).Select(each => each.Value.Words));
        var content = JsonDocument.Parse(web.Sent).RootElement.GetProperty("messages")[0].GetProperty("content").EnumerateArray().ToList();
        Assert.Equal(["text", "image", "text", "image"], content.Select(block => block.GetProperty("type").GetString()));
        Assert.Contains(ClaudeModels.Standard, web.Sent);
        Assert.False(Claude(web, "").IsReady);
    }

    [Fact]
    public async Task AReplyCutShortOrWithNothingInItIsAFailure()
    {
        HandwrittenVerse[] verses = [new("Ruth 1:1", [1], null)];
        await Assert.ThrowsAsync<InvalidDataException>(() => Claude(new Web("""{"verses":[{"picture":1,"words":"One."}]}""", "max_tokens")).ReadAsync(verses, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => Claude(new Web("Nothing to read.")).ReadAsync(verses, default));
    }

    // The screens' words.

    [Fact]
    public void TheScreenSaysWhatIsDoneWhatToCheckAndWhatIsWaiting()
    {
        var chapter = Chapter(31, Verse(1, Typed("In the beginning")), Verse(2, Typed("Now the earth", new WordSpan(0, 3))), Verse(3), Verse(5, Typed("a b", new WordSpan(0, 1), new WordSpan(2, 1)), notFinished: true));

        Assert.Equal("Genesis 1 · 3 of 31 verses", TranslationWords.Status(chapter));
        Assert.Equal(["", "One word to check", "Not read yet", "2 words to check · Not finished"], TranslationWords.Written(chapter).Select(TranslationWords.Under));
        Assert.Equal("Verses 4 and 6 to 31 are waiting for you.", TranslationWords.Waiting(chapter));
        Assert.Equal(2, TranslationWords.ToCheck(chapter));
        Assert.Equal("Genesis 1:1–3, 5", TranslationWords.Place(chapter));
    }

    [Theory]
    [InlineData(5, "Verse 5 is waiting for you.", 1, 2, 3, 4)]
    [InlineData(5, "Verses 2 to 5 are waiting for you.", 1)]
    [InlineData(5, "Verses 1, 3 and 5 are waiting for you.", 2, 4)]
    [InlineData(2, "Every verse has a translation.", 1, 2)]
    public void WhatIsWaitingReadsAsASentence(int verses, string said, params int[] written) =>
        Assert.Equal(said, TranslationWords.Waiting(Chapter(verses, [.. written.Select(verse => Verse(verse))])));

    [Fact]
    public void AnUntouchedOrUnopenedChapterSaysSo()
    {
        Assert.Equal("Nothing written yet", TranslationWords.Place(Chapter(3)));
        Assert.Null(TranslationWords.ToCheck(Chapter(3)));
        Assert.Equal("What you’ve translated couldn’t be opened.", TranslationWords.Status(Chapter(3) with { Unread = true }));
        Assert.Equal("", TranslationWords.Waiting(Chapter(3) with { Unread = true }));
    }

    [Fact]
    public void NextGoesToTheNextWordToCheckThenToTheNextVerse()
    {
        var chapter = Chapter(9, Verse(1, Typed("a", new WordSpan(0, 1))), Verse(2), Verse(4, Typed("b", new WordSpan(0, 1))), Verse(6));

        Assert.Equal(4, TranslationWords.Next(chapter, 2));
        Assert.Equal(1, TranslationWords.Next(chapter, 6));
        var done = Chapter(9, Verse(1), Verse(4), Verse(6));
        Assert.Equal(4, TranslationWords.Next(done, 1));
        Assert.Null(TranslationWords.Next(done, 6));
    }

    [Fact]
    public void AVerseSaysWhenItWasWritten()
    {
        Assert.Equal("Written Mon, March 3", TranslationWords.When(Verse(1)));
        Assert.Equal("Last written Tue, March 4", TranslationWords.When(Assert.Single(VerseTranslation.With([Verse(1)], [Ink(1, 1, Day.AddDays(1))]))));
    }

    [Fact]
    public void TheChaptersWithSomethingWrittenAreListedAndTheLastWrittenOpens()
    {
        VerseTranslation[] book = [Verse(1), Verse(2), new(2, 3, [Ink(2, 3, Day.AddDays(1))])];

        Assert.Equal([(1, "Ruth 1, 2 verses"), (2, "Ruth 2, 1 verse")], TranslationWords.Chapters(Ruth, book));
        Assert.Equal(1, TranslationWords.Opens(book, 1));
        Assert.Equal(2, TranslationWords.Opens(book, 3));
        Assert.Equal(3, TranslationWords.Opens([], 3));
        Assert.Equal(BibleCanon.Books.Count, TranslationWords.Books.Count);
    }
}
