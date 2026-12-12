using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>
/// The unsubscribes Post owes (<see cref="Unsubscribes"/>), kept across a restart in prefs <c>unsubscribes</c> and
/// changed only under one lock, so the long press, its undo and the sync pass can't lose each other's change.
/// </summary>
internal static class UnsubscribeBook
{
    private const string PreferencesName = "unsubscribes";
    private const string BookKey = "book";
    private static readonly object Gate = new();

    public static Unsubscribes Load(Context context) =>
        UnsubscribesCodec.Read(Prefs(context).GetString(BookKey, null));

    public static void Change(Context context, Action<Unsubscribes> change)
    {
        lock (Gate)
        {
            var book = Load(context);
            change(book);
            Prefs(context).Edit()!.PutString(BookKey, UnsubscribesCodec.Write(book))!.Commit();
        }
    }

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
