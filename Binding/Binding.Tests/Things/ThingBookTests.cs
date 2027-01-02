using Binding.Domain.Things;
using Storyworthtelling.Things;

namespace Binding.Tests.Things;

public class ThingBookTests
{
    private static readonly DateTimeOffset Now = new(2030, 5, 4, 18, 12, 0, TimeSpan.Zero);

    private static FoundThing Light(string id, string host = "192.0.2.10") => new(id, ThingRoad.Wiz, ThingKind.Light, host, "ESP01_SHRGB_03");

    [Fact]
    public void NewThingsGetPlainNamesOfTheirOwn()
    {
        var book = ThingBook.Empty.Found(Light("a")).Found(Light("b")).Found(Light("c") with { Kind = ThingKind.Plug });

        Assert.Equal(["Light", "Light 2", "Plug"], book.Entries.Select(entry => entry.Thing.Name));
    }

    [Fact]
    public void AThingFoundAgainKeepsItsNameAndRecordAtItsNewAddress()
    {
        var book = ThingBook.Empty.Found(Light("a")).Named("Wiz:a", " Sofa lamp ").Asked("Wiz:a", Now, Answer(200)).Found(Light("a", "192.0.2.77"));

        var entry = Assert.Single(book.Entries);
        Assert.Equal(("Sofa lamp", "192.0.2.77", 1), (entry.Thing.Name, entry.Thing.Host, entry.Record.Asks.Count));
    }

    [Fact]
    public void AnEmptyNameChangesNothing()
    {
        var book = ThingBook.Empty.Found(Light("a"));
        Assert.Same(book, book.Named("Wiz:a", "  "));
    }

    [Fact]
    public void AThingTakenOffGoesBackWhereItWas()
    {
        var book = ThingBook.Empty.Found(Light("a")).Found(Light("b")).Found(Light("c"));
        var gone = book.Without("Wiz:b");

        Assert.Equal(["a", "c"], gone.Entries.Select(entry => entry.Thing.Id));
        Assert.Equal(["a", "b", "c"], gone.PutBack(book.Entries[1], 1).Entries.Select(entry => entry.Thing.Id));
    }

    [Fact]
    public void PuttingBackAThingFoundMeanwhileDoesNotDoubleIt()
    {
        var book = ThingBook.Empty.Found(Light("a")).Named("Wiz:a", "Sofa lamp");
        var again = book.Without("Wiz:a").Found(Light("a", "192.0.2.77")).PutBack(book.Entries[0], 0);

        var entry = Assert.Single(again.Entries);
        Assert.Equal(("Sofa lamp", "192.0.2.77"), (entry.Thing.Name, entry.Thing.Host));
    }

    [Fact]
    public void MendsAreKeptForAMonth()
    {
        var book = ThingBook.Empty.Found(Light("a")).MendedAt("Wiz:a", Now.AddDays(-40)).MendedAt("Wiz:a", Now.AddDays(-3)).MendedAt("Wiz:a", Now);
        Assert.Equal([Now.AddDays(-3), Now], book.Entries[0].Mended);
    }

    [Fact]
    public void TheWorstComeFirst()
    {
        var book = ThingBook.Empty.Found(Light("fine")).Found(Light("slow")).Found(Light("gone")).Found(Light("new"));
        for (var ask = 0; ask < 6; ask++)
        {
            book = book.Asked("Wiz:fine", Now, Answer(200)).Asked("Wiz:slow", Now, Answer(3100)).Asked("Wiz:gone", Now.AddMinutes(ask), Silent);
        }

        Assert.Equal(["Not answering", "Slow this week", "Quick and steady", "Not asked yet"],
            ThingWords.Sections(book, Now.AddMinutes(10)).Select(section => section.Title));
        Assert.Equal("4 things, 1 not answering", ThingWords.Count(book, Now.AddMinutes(10)));
        Assert.Equal("None yet", ThingWords.Count(ThingBook.Empty, Now));

        string Line(string id) => ThingWords.Line(book.For("Wiz:" + id)!, Now.AddMinutes(10), TimeZoneInfo.Utc);
        Assert.Equal("Silent since 6:12 pm. Missed 6 times this week.", Line("gone"));
        Assert.Equal("About 3 seconds. Never missed.", Line("slow"));
        Assert.Equal("Under half a second. Never missed.", Line("fine"));
        Assert.Equal("Found, and not asked anything yet", Line("new"));
    }

    [Fact]
    public void ASilenceFromAnotherDaySaysWhichDay()
    {
        var book = ThingBook.Empty.Found(Light("a")).Asked("Wiz:a", Now.AddDays(-2), Silent).Asked("Wiz:a", Now, Silent);
        Assert.Equal("Silent since May 2, 6:12 pm.", ThingWords.Since(book.Entries[0], Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void AThingThatTurnsBindingAwaySaysSo()
    {
        var book = ThingBook.Empty.Found(Light("a")).Asked("Wiz:a", Now, new ThingAnswer(ThingOutcome.Refused, TimeSpan.Zero));
        Assert.Equal("It answers, but won’t let Binding in", ThingWords.Line(book.Entries[0], Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void TheLogNeverNamesAThing()
    {
        var thing = ThingBook.Empty.Found(Light("a")).Named("Wiz:a", "Sofa lamp").Entries[0].Thing;
        string[] lines =
        [
            ThingLogLines.Asked(thing, Silent)!, ThingLogLines.Asked(thing, Answer(3100))!,
            ThingLogLines.Mend(thing, "asked again", false), ThingLogLines.Found([Light("a"), Light("b")]), thing.ToString(),
        ];

        Assert.Equal("MISSED Light over Wiz: no answer in 4.3 s", lines[0]);
        Assert.Equal("SLOW Light over Wiz: 3.1 s", lines[1]);
        Assert.Equal("FOUND 2 over Wiz", lines[3]);
        Assert.All(lines, line => Assert.DoesNotContain("Sofa", line, StringComparison.Ordinal));
        Assert.All(lines, line => Assert.DoesNotContain("192.0", line, StringComparison.Ordinal));
        Assert.Null(ThingLogLines.Asked(thing, Answer(200)));
    }

    [Fact]
    public void FindingSaysWhatItHeardAndWhatItCannotWork()
    {
        FoundThing[] found = [Light("a"), Light("b"), Light("c") with { Kind = ThingKind.Plug }, new("t", ThingRoad.Tuya, ThingKind.Other, "192.0.2.5")];
        var makers = FindWords.Makers(found, signedIn: false);

        Assert.Equal("2 lights and 1 plug, on your Wi-Fi", makers[0].Line);
        Assert.Null(makers[0].Act);
        Assert.Equal(FindWords.SignIn, makers[1].Act);
        Assert.Equal("4 found so far, still looking", FindWords.Header(4, looking: true));
        Assert.Equal("Nothing found. Is this phone on your house’s Wi-Fi?", FindWords.Header(0, looking: false));
    }

    [Fact]
    public void GooglesSpeakersShareOneNote()
    {
        FoundThing One(string id, ThingKind kind) => new(id, ThingRoad.Cast, kind, "192.0.2.9");
        FoundThing[] found = [One("a", ThingKind.Speaker), One("b", ThingKind.Speaker), One("c", ThingKind.Display), One("d", ThingKind.Television)];
        var note = Assert.Single(FindWords.Makers(found, signedIn: true));

        Assert.Equal("Google speakers", note.Name);
        Assert.Equal("2 speakers, 1 display and 1 television, on your Wi-Fi", note.Line);
        Assert.Null(note.Act);
        Assert.Equal("FOUND 4 over Cast", ThingLogLines.Found([.. found, found[0] with { Host = "192.0.2.10" }]));
    }

    internal static ThingAnswer Answer(int milliseconds) =>
        new(ThingOutcome.Answered, TimeSpan.FromMilliseconds(milliseconds), new ThingState(true));

    internal static readonly ThingAnswer Silent = new(ThingOutcome.Silent, TimeSpan.FromSeconds(4.3));
}
