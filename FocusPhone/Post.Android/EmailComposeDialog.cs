using Android.App;
using Android.Content;

namespace Post;

/// <summary>
/// Launches the in-app email composer (EmailComposeActivity). Kept as a small
/// helper so the thread action row, the reply action, and the new-conversation
/// flow all open compose the same way. Optional reply prefill (subject +
/// In-Reply-To) threads the reply.
/// </summary>
public static class EmailComposeDialog
{
    public static void Show(
        Activity activity, string toAddress, string displayName,
        string? prefillSubject = null, string? inReplyTo = null)
    {
        var intent = new Intent(activity, typeof(EmailComposeActivity));
        intent.PutExtra(EmailComposeActivity.ExtraTo, toAddress);
        intent.PutExtra(EmailComposeActivity.ExtraName, displayName);
        if (prefillSubject is not null)
        {
            intent.PutExtra(EmailComposeActivity.ExtraSubject, prefillSubject);
        }
        if (inReplyTo is not null)
        {
            intent.PutExtra(EmailComposeActivity.ExtraInReplyTo, inReplyTo);
        }
        activity.StartActivity(intent);
    }

    /// <summary>
    /// A letter to several people at once, or to nobody yet (a new letter to anyone, board 11; Email all, board 12).
    /// </summary>
    public static void ShowLetter(
        Activity activity, IReadOnlyList<string> to, string? subject, string? inReplyTo)
    {
        var intent = new Intent(activity, typeof(EmailComposeActivity));
        intent.PutExtra(EmailComposeActivity.ExtraToAll, to.ToArray());
        if (subject is not null)
        {
            intent.PutExtra(EmailComposeActivity.ExtraSubject, subject);
        }
        if (inReplyTo is not null)
        {
            intent.PutExtra(EmailComposeActivity.ExtraInReplyTo, inReplyTo);
        }
        activity.StartActivity(intent);
    }
}
