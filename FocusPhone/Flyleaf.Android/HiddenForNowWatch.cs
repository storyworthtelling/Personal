using Android.App;
using Android.App.Usage;
using Android.Content;
using Android.OS;
using Android.Provider;
using Android.Views.InputMethods;
using Codex.Domain.Apps;
using Codex.Domain.Post;
using Codex.Domain.Policy;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Flyleaf;

/// <summary>
/// Hides the apps opened and closed within ten seconds (Phase 2, Lapses; owner's rulings, Dec 2026). Each time the
/// shelf comes to the front it reads what the phone's usage record says happened since the last time, whatever opened
/// each app, and keeps what <see cref="QuickClose"/> and <see cref="HiddenForNow"/> decide. An outside app is suspended
/// by the policy pass until it's back; the suite's own only leave the shelf. An alarm brings each one back, and the
/// next look does if the alarm is late. Not verified on a device.
/// </summary>
internal static class HiddenForNowWatch
{
    private const string Tag = "FlyleafHidden";
    private const int TickRequestCode = 2884;

    // not copy: the preference file and its keys are wire names, stored on the phone.
    private const string PrefsName = "hidden-for-now";
    private const string BookKey = "book";
    private const string LookedKey = "looked";

    private static readonly object Gate = new();
    private static readonly string ShelfScreen = Java.Lang.Class.FromType(typeof(HomeActivity)).Name;
    private static readonly string CallScreenName = Java.Lang.Class.FromType(typeof(CallAnswerActivity)).Name;

    /// <summary>Raised, on any thread, when a book left the shelf or came back.</summary>
    public static event Action? Changed;

    public static bool HasAccess(Context context)
    {
        var ops = (AppOpsManager?)context.GetSystemService(Context.AppOpsService);
        return ops?.UnsafeCheckOpNoThrow(AppOpsManager.OpstrGetUsageStats, Process.MyUid(), context.PackageName!)
            == AppOpsManagerMode.Allowed;
    }

    public static void OpenAccessSettings(Context context) => context.StartActivity(new Intent(Settings.ActionUsageAccessSettings));

    /// <summary>The packages off the shelf for now.</summary>
    public static IReadOnlySet<string> Hidden(Context context) =>
        Load(context).At(DateTimeOffset.UtcNow).Select(app => app.Package).ToHashSet(StringComparer.Ordinal);

    /// <summary>What Settings lists: the hidden apps still on the phone, the soonest back first.</summary>
    public static IReadOnlyList<HiddenApp> Listed(Context context) =>
        Load(context).At(DateTimeOffset.UtcNow)
            .Where(app => context.PackageManager!.GetLaunchIntentForPackage(app.Package) is not null)
            .ToList();

    /// <summary>The ones a policy pass suspends.</summary>
    public static IReadOnlySet<string> Blocked(Context context) => Load(context).Blocked(DateTimeOffset.UtcNow, MustRun(context));

    /// <summary>The shelf came to the front: reads what was opened and closed since it last did.</summary>
    public static void Look(Context context)
    {
        var app = context.ApplicationContext ?? context;
        var now = DateTimeOffset.UtcNow;
        Task.Run(() =>
        {
            try
            {
                LookNow(app, now);
            }
            catch (Exception exception)
            {
                HeadLog.Warn(Tag, $"The look at what was opened and closed failed: {ExceptionShape.Describe(exception)}");
            }
        });
    }

    public static void BringBack(Context context, string package) => Change(context, book => book.BringBack(package, DateTimeOffset.UtcNow));

    public static void KeepHidden(Context context, string package) => Change(context, book => book.KeepHidden(package));

    /// <summary>The alarm for an app's return.</summary>
    public static void OnTick(Context context)
    {
        lock (Gate)
        {
            Settle(context, DateTimeOffset.UtcNow);
        }
    }

    /// <summary>Process start: a reboot loses the alarm, so it is armed again here.</summary>
    public static void OnProcessStart(Context context)
    {
        lock (Gate)
        {
            Arm(context, Load(context).NextBack(DateTimeOffset.UtcNow));
        }
    }

    private static void LookNow(Context context, DateTimeOffset now)
    {
        lock (Gate)
        {
            var preferences = Preferences(context);
            var looked = preferences.GetLong(LookedKey, 0);
            var nowMillis = now.ToUnixTimeMilliseconds();
            if (looked > nowMillis)
            {
                looked = 0; // the clock was set back
            }

            preferences.Edit()!.PutLong(LookedKey, nowMillis)!.Commit();
            // The first look only marks where to start: nothing from before the rule was here is held against an app.
            if (looked == 0 || !HasAccess(context))
            {
                Settle(context, now);
                return;
            }

            var messages = Android.Provider.Telephony.Sms.GetDefaultSmsPackage(context);
            var phone = LockedSessionController.DialerPackages(context).ToHashSet(StringComparer.Ordinal);
            var phoneAndText = phone.Append(SmsRole.GoogleMessagesPackage).Append(messages ?? string.Empty).ToHashSet(StringComparer.Ordinal);
            var books = Books(context);
            var recents = PolicyManager.QuerySystemRecentsPackage(context);

            ScreenPart PartOf(ScreenMoment moment)
            {
                if (moment.Package == context.PackageName)
                {
                    return moment.Screen == ShelfScreen ? ScreenPart.Shelf
                        : moment.Screen == CallScreenName ? ScreenPart.Call
                        : ScreenPart.Passing;
                }

                return moment.Package == recents ? ScreenPart.Recents
                    : phone.Contains(moment.Package) ? ScreenPart.Call
                    : books.Contains(moment.Package) ? ScreenPart.Book
                    : ScreenPart.Passing;
            }

            // The shelf's own arrival may not be in the record yet, so it's added.
            var moments = Moments(context, looked, nowMillis)
                .Append(new ScreenMoment(ScreenMomentKind.Shown, now, context.PackageName!, ShelfScreen));
            var closed = QuickClose.Find(moments, PartOf, QuickClose.Borrowed)
                .Where(quick => HiddenForNow.MayHide(quick.Package, phoneAndText))
                .ToList();
            if (closed.Count == 0)
            {
                Settle(context, now);
                return;
            }

            var book = closed.Aggregate(Load(context), (hidden, quick) => hidden.After(quick.Package, quick.At, TimeZoneInfo.Local));
            Save(context, book);
            HeadLog.Info(Tag, $"QUICK CLOSE {closed.Count} hidden, {book.At(now).Count} hidden now");
            Settle(context, now, changed: true);
        }
    }

    private static IReadOnlyList<ScreenMoment> Moments(Context context, long from, long to)
    {
        var moments = new List<ScreenMoment>();
        var events = (context.GetSystemService(Context.UsageStatsService) as UsageStatsManager)?.QueryEvents(from, to);
        if (events is null)
        {
            HeadLog.Warn(Tag, "The usage record gave nothing.");
            return moments;
        }

        using var read = new UsageEvents.Event();
        while (events.HasNextEvent && events.GetNextEvent(read))
        {
            var at = DateTimeOffset.FromUnixTimeMilliseconds(read.TimeStamp);
            switch (read.EventType)
            {
                case UsageEventType.ActivityResumed:
                    moments.Add(new ScreenMoment(ScreenMomentKind.Shown, at, read.PackageName ?? string.Empty, read.ClassName ?? string.Empty));
                    break;
                case UsageEventType.ScreenNonInteractive or UsageEventType.KeyguardShown or UsageEventType.DeviceShutdown:
                    moments.Add(new ScreenMoment(ScreenMomentKind.Dark, at));
                    break;
            }
        }

        return moments;
    }

    // The apps that can stand on the shelf: anything with a launcher entry but the browsers, which never do.
    private static HashSet<string> Books(Context context)
    {
        var manager = context.PackageManager!;
        var launcher = new Intent(Intent.ActionMain).AddCategory(Intent.CategoryLauncher)!;
        var books = manager.QueryIntentActivities(launcher, Android.Content.PM.PackageInfoFlags.MatchAll)
            .Select(found => found.ActivityInfo!.PackageName!)
            .ToHashSet(StringComparer.Ordinal);
        books.ExceptWith(ShelfSceneBuilder.BrowserPackages(manager));
        return books;
    }

    // What leaves the shelf but is never blocked: the clock, whose alarm has to ring, and the keyboard.
    private static IReadOnlySet<string> MustRun(Context context)
    {
        var alarms = context.PackageManager!
            .QueryIntentActivities(new Intent(AlarmClock.ActionSetAlarm), Android.Content.PM.PackageInfoFlags.MatchAll)
            .Select(found => found.ActivityInfo!.PackageName!);
        var keyboards = (context.GetSystemService(Context.InputMethodService) as InputMethodManager)?.EnabledInputMethodList?
            .Select(keyboard => keyboard.PackageName!) ?? [];
        return alarms.Concat(keyboards).ToHashSet(StringComparer.Ordinal);
    }

    private static void Change(Context context, Func<HiddenForNow, HiddenForNow> change)
    {
        lock (Gate)
        {
            var book = change(Load(context));
            Save(context, book);
            Arm(context, book.NextBack(DateTimeOffset.UtcNow));
        }
    }

    // Lets go of what is back, applies the policy if anything moved, and arms the next return. Called with the gate held.
    private static void Settle(Context context, DateTimeOffset now, bool changed = false)
    {
        var stored = Load(context);
        var book = stored.Pruned(now);
        if (book.Apps.Count != stored.Apps.Count)
        {
            Save(context, book);
            changed = true;
        }

        Arm(context, book.NextBack(now));
        if (!changed)
        {
            return;
        }

        if (PolicyManager.IsDeviceOwner(context))
        {
            PolicyManager.ApplyCurrentPolicy(context);
        }
        else if (HardcoverLink.HoldsTheLockdown(context))
        {
            // The suspend is the lockdown's (release 3): Hardcover gets the whole list and applies it.
            TellHardcover(context, book, now);
        }

        Changed?.Invoke();
    }

    /// <summary>Right after the transfer: Hardcover gets the list at once, not at the next change.</summary>
    public static void TellHardcoverNow(Context context)
    {
        lock (Gate)
        {
            TellHardcover(context, Load(context), DateTimeOffset.UtcNow);
        }
    }

    // What is blocked now, each with when it comes back; Hardcover holds it until then.
    private static void TellHardcover(Context context, HiddenForNow book, DateTimeOffset now)
    {
        var blocked = book.Blocked(now, MustRun(context));
        var until = book.At(now).Where(app => blocked.Contains(app.Package))
            .GroupBy(app => app.Package)
            .ToDictionary(group => group.Key, group => group.Max(app => app.BackAt), StringComparer.Ordinal);
        HardcoverLink.HiddenForNow(context, until);
    }

    private static ISharedPreferences Preferences(Context context) =>
        context.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;

    private static HiddenForNow Load(Context context) => HiddenForNowCodec.Read(Preferences(context).GetString(BookKey, null));

    private static void Save(Context context, HiddenForNow book) =>
        Preferences(context).Edit()!.PutString(BookKey, HiddenForNowCodec.Write(book))!.Commit();

    private static void Arm(Context context, DateTimeOffset? at)
    {
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms)
        {
            return;
        }

        var tick = PendingIntent.GetBroadcast(
            context, TickRequestCode, new Intent(context, typeof(HiddenForNowTickReceiver)),
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
        if (at is not { } back)
        {
            alarms.Cancel(tick);
            return;
        }

        var delay = Math.Max(1000, (long)(back - DateTimeOffset.UtcNow).TotalMilliseconds);
        alarms.SetAndAllowWhileIdle(AlarmType.ElapsedRealtimeWakeup, SystemClock.ElapsedRealtime() + delay, tick);
    }
}

/// <summary>The alarm that brings a hidden app back. Not exported: only the alarm Flyleaf set itself reaches it.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public class HiddenForNowTickReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null)
        {
            HiddenForNowWatch.OnTick(context);
        }
    }
}
