using Codex.Domain.Post;
using Codex.Ui;

namespace Post;

/// <summary>
/// What a send that went wrong says, in the dog-ear where it was sent from: the reply bar, the compose card, or a
/// picture forwarded from the Rolodex (Phase 2, release 1). Null when it went, or is on its way.
/// </summary>
internal static class TextDeliveryNotice
{
    public static DogEar.Notice? Problem(TextDelivery delivery) => delivery switch
    {
        { Path: TextSendPath.Unavailable } => NotSent(TextSend.UnavailableReason),
        { Path: TextSendPath.GroupMms, Failure: MmsAttachmentTooLargeException } => new DogEar.Notice(
            "That attachment is too large to send.",
            "It never reached the carrier — pick a smaller photo or video, or trim the clip first.",
            PaperTheme.ProblemMark),
        { Path: TextSendPath.GroupMms, Failure: not null } => NotSent("It stopped before it went anywhere. Try again."),
        { Path: TextSendPath.GroupMms } => null,
        { Failure: not null } => NotSent(
            "Google Messages couldn’t be reached, and the phone couldn’t send it as a plain text either. Try again in a moment."),
        _ => null,
    };

    public static DogEar.Notice NotSent(string detail) => new("That text didn’t go out.", detail, PaperTheme.ProblemMark);
}
