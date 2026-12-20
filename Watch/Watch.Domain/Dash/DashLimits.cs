namespace Watch.Domain.Dash;

/// <summary>
/// How much one Dash message carries. Both ends hold to these: Post cuts to them before it encodes, and
/// <see cref="DashCodec"/> refuses a message past any of them. They are chosen, not measured: a wrist shows a few rows
/// and a few lines, and every message stays under <see cref="MaxBytes"/>, well inside the 100 KB the Data Layer documents
/// for a data item (a message's own limit was not found documented; the device run says). A photo is shrunk on the
/// phone to <see cref="PhotoBytes"/> so that it, too, crosses as one message (B5).
/// </summary>
public static class DashLimits
{
    /// <summary>Correspondences on People waiting.</summary>
    public const int People = 24;

    /// <summary>The last messages of a conversation.</summary>
    public const int Messages = 16;

    /// <summary>Mail lines.</summary>
    public const int MailLines = 16;

    /// <summary>Members named for a group.</summary>
    public const int Members = 12;

    /// <summary>Numbers a new text goes to.</summary>
    public const int Recipients = 20;

    /// <summary>Attachments named on one message.</summary>
    public const int Attachments = 8;

    /// <summary>A name, a sender, a title: characters.</summary>
    public const int Name = 60;

    /// <summary>The one line under a name: characters.</summary>
    public const int Line = 120;

    /// <summary>A message's words in a conversation: characters.</summary>
    public const int MessageText = 640;

    /// <summary>A mail's subject: characters.</summary>
    public const int Subject = 120;

    /// <summary>A text or a note from the wrist: characters.</summary>
    public const int SendText = 4000;

    /// <summary>A number as typed or dictated: characters.</summary>
    public const int Number = 40;

    /// <summary>The longest undo window the wrist may ask for: Android's longest time to take action.</summary>
    public static readonly TimeSpan MaxWindow = TimeSpan.FromMinutes(2);

    /// <summary>The most one encoded message may be.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>A photo's JPEG, shrunk on the phone to fit (B5): bytes. Written as base64 it still leaves the message under <see cref="MaxBytes"/>.</summary>
    public const int PhotoBytes = 40 * 1024;

    /// <summary>
    /// A photo's JPEG whole, for its own screen (Release 2): bytes. Written as base64, with its envelope, it still leaves the
    /// message under <see cref="MaxBytes"/>.
    /// </summary>
    public const int WholePhotoBytes = 46 * 1024;

    /// <summary>Contacts on one page of the Rolodex (B6): a whole page of the longest names still fits one message.</summary>
    public const int RolodexPage = 200;

    /// <summary>Pages of the Rolodex at most (B6): a book past their contacts is cut, in Post's order.</summary>
    public const int RolodexPages = 20;

    /// <summary>The longest call Post may say a call lasted (B7): a day, past any call a person has.</summary>
    public static readonly TimeSpan CallLength = TimeSpan.FromHours(24);
}
