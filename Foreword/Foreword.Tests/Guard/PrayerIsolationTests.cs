using System.Reflection;
using System.Text.RegularExpressions;
using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Xunit;

namespace Foreword.Tests.Guard;

/// <summary>
/// Prayer content is isolated by <b>type</b>, not by discipline (D15, guard G8).
///
/// <para>The three public composers — the brief's opening, the calendar's narrator, the checklist's
/// coach — must be structurally unable to receive it, and the writers that push the morning out to
/// Google must never see it either. A rule would hold until the morning somebody forgot, and the
/// failure would be silent: a prompt carrying one extra paragraph returns a perfectly good
/// sentence, and nothing on the page would look wrong.</para>
/// </summary>
public class PrayerIsolationTests
{
    /// <summary>
    /// The one hole a type cannot close. Interpolate anything into a prompt and C# calls
    /// <c>ToString</c> for you, with no cast, no warning and nothing to review. So the answer is
    /// that the string form is not the text.
    /// </summary>
    [Fact]
    public void TheTextIsNeverWhatInterpolationPutsInAPrompt()
    {
        var prayer = PrayerText.Of("Dad — the scan on the 14th");

        var prompt = $"Write one line for this morning. Context: {prayer}";

        Assert.DoesNotContain("scan", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Dad", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(PrayerText.Redacted, prompt);
    }

    /// <summary>String.Format and ToString() reach the same method, so both are pinned.</summary>
    [Fact]
    public void NorWhatStringFormatPutsInOne()
    {
        var prayer = PrayerText.Of("Still turning over whether to say something to Dan.");

        Assert.DoesNotContain("Dan", string.Format("{0}", prayer));
        Assert.DoesNotContain("Dan", prayer.ToString());
    }

    /// <summary>
    /// The text comes out only for a declared reader. A <c>null</c> reader is the shape a leak
    /// takes when somebody wants the string and has nothing to pass — so it throws rather than
    /// obliging.
    /// </summary>
    [Fact]
    public void TheTextComesOutOnlyForADeclaredReader()
    {
        var prayer = PrayerText.Of("The Kellers, moving");

        Assert.Equal("The Kellers, moving", prayer.ReadBy(new PermittedReader()));
        Assert.Throws<ArgumentNullException>(() => prayer.ReadBy(null!));
    }

    /// <summary>
    /// And the list of readers is enumerated here rather than trusted. A fifth implementation is
    /// not a bug in itself — it is a decision, and this is what makes it one.
    /// </summary>
    [Fact]
    public void OnlyTheDeclaredFewReadIt()
    {
        var readers = new[]
            {
                typeof(PrayerText).Assembly,
                typeof(Infrastructure.Pdf.PdfComposer).Assembly,
            }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => typeof(IPrayerReader).IsAssignableFrom(type))
            .Where(type => type is { IsInterface: false, IsAbstract: false })
            .Select(type => type.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.Equal(
            new[]
            {
                "ClaudeJournalTranscriber",
                "ClaudePastoralComposer",
                "DrivePrayerArchive",
                "PrayerPages",
            },
            readers);
    }

    /// <summary>
    /// The public composers and the Google writers do not so much as name a prayer type. This is
    /// the structural half: the runtime guards above say a leak would carry nothing, and this says
    /// there is no wire to leak down.
    /// </summary>
    [Fact]
    public void NoPublicComposerOrGoogleWriterNamesAPrayerType()
    {
        var publicSurfaces = new Dictionary<string, string>
        {
            ["Foreword.Infrastructure/Pdf/PdfComposer.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Pdf/PdfComposer.cs"),
            ["Foreword.Infrastructure/Pdf/ForewordPage.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Pdf/ForewordPage.cs"),
            ["Foreword.Infrastructure/Pdf/DayPdfComposer.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Pdf/DayPdfComposer.cs"),
            ["Foreword.Infrastructure/Pdf/ChecklistPage.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Pdf/ChecklistPage.cs"),
            ["Foreword.Infrastructure/Tasks/ClaudeTaskReader.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Tasks/ClaudeTaskReader.cs"),
            ["Foreword.Infrastructure/Google/GoogleTasksClient.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Google/GoogleTasksClient.cs"),
            ["Foreword.Infrastructure/Google/GoogleCalendarClient.cs"] = Path.Combine(Root(), "Foreword.Infrastructure/Google/GoogleCalendarClient.cs"),
            // Moved out of Foreword entirely into the shared Storyworthtelling.Handwriting library
            // (Index-P11 Release F). Still checked here because it used to be one of Foreword's own
            // public surfaces — even though the shared library has no reference to Foreword.Domain
            // at all, so it is now structurally unable to name a Prayer type, which is a stronger
            // guarantee than the regex below, not a weaker one.
            ["Storyworthtelling.Handwriting/ClaudeVisionHandwritingExtractor.cs"] =
                Path.Combine(Root(), "..", "Storyworthtelling.Handwriting", "ClaudeVisionHandwritingExtractor.cs"),
        };

        var offenders = new List<string>();

        foreach (var (label, path) in publicSurfaces)
        {
            Assert.True(File.Exists(path), $"{label} has moved; this guard is now watching nothing.");

            var source = File.ReadAllText(path);
            foreach (Match match in Regex.Matches(source, @"\b(PrayerText|PrayerDocument|JournalEntry|IPrayerReader|PrayerRequest)\b"))
            {
                offenders.Add($"{label}: {match.Value}");
            }
        }

        Assert.True(offenders.Count == 0,
            "These compose a public prompt or write to Google, and a prayer type has reached them:\n"
            + string.Join("\n", offenders));
    }

    /// <summary>
    /// The pastoral composer <i>reads</i> the owner's voice and can write nothing back (audit W10.2).
    ///
    /// <para>The voice profile is one file every app in the suite reads. A composer that could write it
    /// would be a path from the most private thing the owner writes into the most widely shared file they
    /// have — and it would look, in code, exactly like reuse. So it is handed the read half only,
    /// <c>IVoiceProfileSource</c>, and never names the store, the voice client (whose refine is how a
    /// document reaches the profile), the messenger, or a save.</para>
    /// </summary>
    [Fact]
    public void ThePastoralComposerReadsTheVoiceAndCannotWriteIt()
    {
        var source = File.ReadAllText(Path.Combine(
            Root(), "Foreword.Infrastructure/Prayer/ClaudePastoralComposer.cs"));
        var code = string.Join('\n', source.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        Assert.Contains("IVoiceProfileSource", code);
        foreach (var forbidden in new[]
                 { "IVoiceProfileStore", "IVoiceClient", "VoiceClient", "VoicedMessenger", "SaveAsync", "RefineAsync" })
        {
            Assert.False(Regex.IsMatch(code, $@"\b{forbidden}\b"),
                $"the pastoral composer reaches a way to write the shared voice: {forbidden}");
        }
    }

    /// <summary>
    /// Every place in the app that reads prayer content, enumerated by <b>source</b> rather than by
    /// reflection.
    ///
    /// <para>The reflective check above can only see the two assemblies a test can load, and the
    /// phone is not one of them — the rotations editor reads the names on a list, so there is a
    /// fifth reader that the reflective test is structurally unable to notice. This one reads the
    /// repository, which is the only way to see all of them.</para>
    ///
    /// <para>A sixth entry here is not a bug in itself. It is a decision, and this is what makes it
    /// one instead of a diff nobody looked twice at — which is how "while we are here, let us also
    /// send it to X" gets written.</para>
    /// </summary>
    [Fact]
    public void EveryPlaceThatReadsPrayerContentIsOneOfTheDeclaredFew()
    {
        string[] allowed =
        [
            // The four in Domain and Infrastructure.
            "DrivePrayerArchive.cs",
            "PrayerArchiveCodec.cs",
            "ClaudePastoralComposer.cs",
            "ClaudeJournalTranscriber.cs",
            "PrayerPages.cs",

            // And the one on the phone: the screen that edits the standing lists.
            "RotationEditPage.xaml.cs",
        ];

        var offenders = new List<string>();

        foreach (var project in new[] { "Foreword.Infrastructure", "Foreword.Android", "Foreword.Domain" })
        {
            foreach (var file in Directory.EnumerateFiles(
                Path.Combine(Root(), project), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                var name = Path.GetFileName(file);

                // PrayerText itself is where ReadBy is defined.
                if (allowed.Contains(name) || name == "PrayerText.cs")
                {
                    continue;
                }

                if (Regex.IsMatch(File.ReadAllText(file), @"\.ReadBy\s*\("))
                {
                    offenders.Add($"{project}/{name}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "These read prayer content and aren’t one of the declared readers:\n"
            + string.Join("\n", offenders));
    }

    /// <summary>
    /// What the pen left on the reading pages is kept as strokes and read by nobody (owner's ruling). These are the files that
    /// may handle a stroke at all: where it is read off the page, kept, printed and shown. None of them talks to a model, to
    /// Google's calendar or tasks, or to the voice, and one more is a decision.
    /// </summary>
    [Fact]
    public void OnlyThePagesTheFileAndTheScreenHandleThePensStrokes()
    {
        string[] allowed =
        [
            "PenNotes.cs", "PenReader.cs", "PenWords.cs", "IPenNotes.cs", "PrayerModels.cs",
            "PenNotesCodec.cs", "DrivePenNotes.cs", "ReadingPen.cs", "ReadingPages.cs", "PrayerDeliveryService.cs",
            "PenNotesPage.cs", "HandwritingView.cs",
            // The owner's translation is written with the same pen, and is kept and printed apart from the notes.
            "Translation.cs", "InterlinearPages.cs",
        ];
        var handling = new[] { "Foreword.Infrastructure", "Foreword.Android", "Foreword.Domain" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(Root(), project), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"\b(PenNote|PenStroke|PenMorning)\b"))
            .ToList();

        Assert.Equal(allowed.Order(), handling.Select(file => Path.GetFileName(file)!).Order());
        Assert.DoesNotContain(handling, file => Regex.IsMatch(File.ReadAllText(file), @"\b(ClaudeMessagesClient|IGoogleCalendarClient|ITaskStore|IVoiceProfile\w*)\b"));
    }

    /// <summary>
    /// The one thing the pen writes on the reading pages that Claude does read is the owner's translation (owner's ruling), and
    /// it is handed pictures of those lines alone. What draws them can be given a verse's translation and nothing else, and
    /// what sends them never holds a stroke, a note or a page.
    /// </summary>
    [Fact]
    public void OnlyTheTranslationsOwnLinesAreEverReadToText()
    {
        var drawn = typeof(TranslationPictures).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.Equal([typeof(VerseTranslation)], drawn.SelectMany(method => method.GetParameters()).Select(parameter => parameter.ParameterType));

        foreach (var file in new[] { "ClaudeTranslationReader.cs", "TranslationTyping.cs", "TranslationPictures.cs" })
        {
            var source = File.ReadAllText(Path.Combine(Root(), "Foreword.Infrastructure/Reading", file));
            Assert.DoesNotMatch(@"\b(PenNote|PenPage|PenMorning|IPenNotes|PrayerText|RemarkableDoc|PdfBytes)\b", source);
        }
    }

    private sealed class PermittedReader : IPrayerReader
    {
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Foreword.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
