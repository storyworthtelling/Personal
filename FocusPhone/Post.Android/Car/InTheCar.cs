using Android.Content;
using Android.Database;
using Codex.Domain.Car;
using Codex.Ui;

namespace Post;

/// <summary>
/// Whether the phone is running Android Auto now, asked of Android Auto itself (the provider and broadcast androidx's
/// CarConnection reads), and what is kept about the car on this phone: the ticks and the last drive.
/// </summary>
internal static class InTheCar
{
    public const string Tag = "Car"; // not copy: a log tag

    private const string Updated = "androidx.car.app.connection.action.CAR_CONNECTION_UPDATED"; // not copy: a platform action
    private const string Connection = "content://androidx.car.app.connection"; // not copy: a provider
    private const string StateColumn = "CarConnectionState"; // not copy: its column

    private const string PreferencesName = "car"; // not copy: a preferences file name
    private const string PeopleKey = "people"; // not copy: a preferences key
    private const string GroupsKey = "groups"; // not copy: a preferences key
    private const string VoicemailsKey = "voicemails"; // not copy: a preferences key
    private const string DriveKey = "drive"; // not copy: a preferences key

    private static readonly Lock Gate = new();
    private static ConnectionReceiver? watching;
    private static bool connected;

    /// <summary>Asked each time a text arrives, since Post may have been started by that very text. A phone without Android Auto isn't in the car.</summary>
    public static bool Now(Context context)
    {
        try
        {
            using var cursor = context.ContentResolver!.Query(Android.Net.Uri.Parse(Connection)!, [StateColumn], null, null, null);
            return cursor is not null && cursor.MoveToFirst() && cursor.GetInt(0) != 0;
        }
        catch (Exception e) when (e is Java.Lang.Exception or InvalidOperationException)
        {
            HeadLog.Quiet(Tag, "CAR the connection couldn’t be read", e);
            return false;
        }
    }

    /// <summary>Hears the car come and go for as long as the process lives, so each drive is counted by itself.</summary>
    public static void Watch(Context context)
    {
        lock (Gate)
        {
            if (watching is not null)
            {
                return;
            }
            watching = new ConnectionReceiver();
            // Exported, since Android Auto is the one that sends it; it carries nothing and only has the state asked again.
            context.RegisterReceiver(watching, new IntentFilter(Updated), ReceiverFlags.Exported);
        }
        Task.Run(() => Heard(context));
    }

    public static CarTicks Ticks(Context context)
    {
        var kept = Preferences(context);
        return new CarTicks(kept.GetBoolean(PeopleKey, true), kept.GetBoolean(GroupsKey, true), kept.GetBoolean(VoicemailsKey, true));
    }

    public static void Keep(Context context, CarTicks ticks) =>
        Preferences(context).Edit()!
            .PutBoolean(PeopleKey, ticks.People)!.PutBoolean(GroupsKey, ticks.Groups)!.PutBoolean(VoicemailsKey, ticks.Voicemails)!
            .Apply();

    public static CarDrive? LastDrive(Context context) => CarDrive.Read(Preferences(context).GetString(DriveKey, null));

    public static void Count(Context context, Func<CarDrive?, DateTimeOffset, CarDrive> change)
    {
        lock (Gate)
        {
            Preferences(context).Edit()!.PutString(DriveKey, change(LastDrive(context), DateTimeOffset.UtcNow).Write())!.Commit();
        }
    }

    private static void Heard(Context context)
    {
        var now = Now(context);
        lock (Gate)
        {
            if (now == connected)
            {
                return;
            }
            connected = now;
        }
        HeadLog.Info(Tag, now ? "CAR connected" : "CAR disconnected"); // not copy: a log line
        // Leaving counts too: a short stop is measured from when the car went quiet, not from the last text.
        Count(context, now ? CarDrive.Connected : CarDrive.Left);
    }

    private static ISharedPreferences Preferences(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    private sealed class ConnectionReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context?.ApplicationContext is { } app)
            {
                Task.Run(() => Heard(app));
            }
        }
    }
}
