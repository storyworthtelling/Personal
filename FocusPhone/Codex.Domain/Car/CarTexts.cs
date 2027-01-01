using System.Globalization;
using System.Text.RegularExpressions;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Storyworthtelling.Time;

namespace Codex.Domain.Car;

/// <summary>What the car reads aloud, as ticked in Post's Settings; everything to start with.</summary>
public sealed record CarTicks(bool People = true, bool Groups = true, bool Voicemails = true)
{
    public bool Any => People || Groups || Voicemails;
}

/// <summary>A message as the car comes up with it: whose it is, and the words it reads.</summary>
public sealed record CarText(string Sender, string? Group, string Words);

/// <summary>
/// Which arriving texts the car reads, and how (the owner's approved boards 6 to 8): texts from people, group texts headed
/// by the group's name, and voicemails once their transcript is here. A one-time code is never read out, and neither is
/// anything whose tick is off. Spam is turned away before this is asked.
/// </summary>
public static class CarTexts
{
    // Fi writes how long a voicemail ran as "(0:42)" before its words.
    private static readonly Regex Length = new(@"\((\d{1,2}):(\d{2})\)", RegexOptions.CultureInvariant);

    public static CarText? For(TimelineItem arriving, string sender, string? group, CarTicks ticks)
    {
        if (!arriving.Incoming || arriving.Kind is not (TimelineItemKind.Message or TimelineItemKind.Voicemail))
        {
            return null;
        }

        // Fi sends a voicemail as a text from the caller's own number, and only the phone's own store reads it as one.
        if (arriving.Kind == TimelineItemKind.Voicemail
            || (!arriving.IsGroup && FiVoicemail.TryParse(arriving.ContactKey, arriving.Snippet, arriving.TimestampUtc) is not null))
        {
            return ticks.Voicemails && Transcript(arriving) is { } words
                ? new CarText(sender, null, $"{Opening(arriving.Snippet!)}. {words}")
                : null;
        }

        if (arriving.IsGroup)
        {
            return ticks.Groups ? new CarText(sender, group ?? "Group", Spoken(MailboxBundles.WordsOf(arriving))) : null;
        }
        return ticks.People && !AccessCodes.IsCode(arriving)
            ? new CarText(sender, null, Spoken(MailboxBundles.WordsOf(arriving)))
            : null;
    }

    private static string? Transcript(TimelineItem voicemail)
    {
        var words = voicemail.Kind == TimelineItemKind.Voicemail
            ? VoicemailTranscript.Extract(voicemail.Snippet)
            : FiVoicemail.TryParse(voicemail.ContactKey, voicemail.Snippet, voicemail.TimestampUtc)?.Snippet;
        return string.IsNullOrWhiteSpace(words) || words == "Voicemail" ? null : words; // not copy: the label of one with no words
    }

    private static string Opening(string words)
    {
        var length = Length.Match(words);
        if (!length.Success)
        {
            return "Voicemail";
        }
        var span = new TimeSpan(0, int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(length.Groups[2].Value, CultureInfo.InvariantCulture));
        return $"Voicemail, {Quantities.Clip(span)}";
    }

    // A text with nothing in it still says that it came.
    private static string Spoken(string words) => words == "[MMS]" ? "New message" : words; // not copy: the placeholder of a wordless MMS
}
