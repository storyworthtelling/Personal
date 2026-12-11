using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>The links from a contact's addresses to the Index account their statements update, kept on this phone.</summary>
internal static class StatementLinkStore
{
    private const string Preferences = "statementLinks";
    private const string Key = "links";

    public static StatementLinks Load(Context context) =>
        StatementLinksCodec.Decode(context.GetSharedPreferences(Preferences, FileCreationMode.Private)!.GetString(Key, null));

    public static void Save(Context context, StatementLinks links) =>
        context.GetSharedPreferences(Preferences, FileCreationMode.Private)!.Edit()!.PutString(Key, StatementLinksCodec.Encode(links))!.Apply();
}
