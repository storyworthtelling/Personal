using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Codex.Domain.Car;

/// <summary>A spoken reply that didn't go, kept until the Mailbox next opens: who it was to, and what was said.</summary>
public sealed record LostReply(string To, string Words, bool MayHaveGone);

/// <summary>Where a reply spoken in the car goes, and what is said when it doesn't.</summary>
public static class CarReplies
{
    /// <summary>
    /// The phone's own reply target for the correspondence; for one the Mailbox no longer holds, the number it came from.
    /// Null when nothing can carry it: a caller with no number, or a group Post doesn't know everyone in.
    /// </summary>
    public static ReplyTarget? Target(ContactThread? thread, string key, string? conversationId)
    {
        if (thread is not null)
        {
            return ReplyTarget.For(thread);
        }
        return ReplyTarget.IsPhone(key) ? new ReplyTarget([key], conversationId, ToGroup: false) : null;
    }

    /// <summary>What the car reads out in place of a reply that didn't go.</summary>
    public static string Spoken(bool mayHaveGone, bool hadTarget) =>
        mayHaveGone ? "Your reply may not have gone. It’s waiting in Post."
        : hadTarget ? "Your reply didn’t go. It’s waiting in Post."
        : "Your reply can’t be sent there. It’s waiting in Post.";

    /// <summary>The Mailbox's notice of it: a heading, then the words, so nothing said is lost.</summary>
    public static (string Title, string Detail) Notice(LostReply lost) =>
        (lost.MayHaveGone ? $"Your spoken reply to {lost.To} may not have gone." : $"Your spoken reply to {lost.To} didn’t go.",
            $"You said: “{lost.Words}”. Open the conversation to send it.");
}
