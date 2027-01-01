namespace Post;

/// <summary>
/// Who owns which notice behind the fold. Several parts of a screen raise them
/// independently — the shell watches the SMS role, the Mailbox watches the sync — and each
/// one sets and clears only its own, so neither can silently erase the other's.
/// </summary>
internal static class NoticeKeys
{
    public const string SmsRole = "sms-role";
    public const string Sync = "sync";
    public const string Block = "block";
    public const string Attachment = "attachment";
    public const string ProposedDate = "proposed-date";
    public const string EventAsk = "event-ask";
    public const string FlyerAsk = "flyer-ask";
    public const string Photos = "photos";
    public const string CallNote = "call-note";
    public const string MmsSend = "mms-send";
    public const string CarReply = "car-reply";
    public const string Rolodex = "rolodex";
    public const string Filing = "filing";
    public const string TextAlerts = "text-alerts";
    public const string Junk = "junk";
    public const string Work = "message-work";

    /// <summary>One request found in a message; the ask's id follows, so each waits on the page as its own row.</summary>
    public const string Asked = "found-ask:";
    public const string Newsletters = "newsletters";
    public const string Statements = "statements";
    public const string Unsubscribes = "unsubscribes";
}
