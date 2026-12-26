using System.Text.Json;
using Codex.Domain.Policy;
using Storyworthtelling.Time;

namespace Codex.Domain.Apps;

/// <summary>One app off the shelf for now: when it returns by itself, and when it returns if the owner asked for it back.</summary>
public sealed record HiddenApp(string Package, DateTimeOffset Until, DateTimeOffset? BroughtBackAt = null)
{
    /// <summary>When it is back: the sooner of the two.</summary>
    public DateTimeOffset BackAt => BroughtBackAt is { } asked && asked < Until ? asked : Until;
}

/// <summary>
/// The apps hidden for being opened and closed within ten seconds (<see cref="QuickClose"/>; owner's rulings, Dec
/// 2026). Each app is counted by itself: the first quick close of a day hides it for an hour, the next until the day
/// turns at five. Asking for one back takes five minutes, and its count for the day stands.
/// </summary>
public sealed record HiddenForNow(DateOnly Day, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<HiddenApp> Apps)
{
    public static readonly TimeSpan FirstTime = TimeSpan.FromHours(1);

    /// <summary>How long after Bring back the book returns.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(5);

    /// <summary>The day turns at five in the morning, as it does for the rest of the suite.</summary>
    public static readonly TimeOnly DayTurns = new(5, 0);

    public static HiddenForNow Empty { get; } = new(default, new Dictionary<string, int>(StringComparer.Ordinal), []);

    /// <summary>
    /// Takes an app off the shelf for a quick close at <paramref name="at"/>, whose offset is the phone's own zone.
    /// </summary>
    public HiddenForNow After(string package, DateTimeOffset at, TimeZoneInfo zone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        var today = DayOf(at, zone);
        var counts = today == Day
            ? new Dictionary<string, int>(Counts, StringComparer.Ordinal)
            : new Dictionary<string, int>(StringComparer.Ordinal);
        counts[package] = counts.GetValueOrDefault(package) + 1;

        var until = counts[package] == 1 ? at + FirstTime : NextTurn(at, zone);
        if (Apps.FirstOrDefault(app => app.Package == package) is { } already && already.BackAt > at && already.Until > until)
        {
            until = already.Until;
        }

        return new HiddenForNow(today, counts, [.. Apps.Where(app => app.Package != package), new HiddenApp(package, until)]);
    }

    /// <summary>The apps still off the shelf, the soonest back first.</summary>
    public IReadOnlyList<HiddenApp> At(DateTimeOffset now) =>
        Apps.Where(app => app.BackAt > now).OrderBy(app => app.BackAt).ToList();

    public HiddenForNow Pruned(DateTimeOffset now) => this with { Apps = At(now) };

    /// <summary>Starts the five-minute wait; asking twice doesn't start it over.</summary>
    public HiddenForNow BringBack(string package, DateTimeOffset now) =>
        With(package, app => app.BroughtBackAt is null ? app with { BroughtBackAt = now + Wait } : app);

    /// <summary>Calls the wait off.</summary>
    public HiddenForNow KeepHidden(string package) => With(package, app => app with { BroughtBackAt = null });

    public DateTimeOffset? NextBack(DateTimeOffset now) => At(now) is [var first, ..] ? first.BackAt : null;

    /// <summary>
    /// Whether an app may ever be hidden: anything but the phone, texts, Post and Maps.
    /// <paramref name="phoneAndText"/> is the phone's own dialer and messages apps.
    /// </summary>
    public static bool MayHide(string package, IReadOnlySet<string> phoneAndText) =>
        package != PolicyContext.CommunicationPackage
        && package != PolicyContext.MapsPackage
        && package != PolicyContext.LauncherPackage
        && !phoneAndText.Contains(package);

    /// <summary>
    /// The hidden apps that are blocked as well as off the shelf: everything but the owner's suite and
    /// <paramref name="mustRun"/> (the clock, whose alarm has to ring, and whatever else the phone can't do without).
    /// </summary>
    public IReadOnlySet<string> Blocked(DateTimeOffset now, IReadOnlySet<string> mustRun) =>
        At(now).Select(app => app.Package)
            .Where(package => !package.StartsWith(PolicyContext.OwnerPackagePrefix, StringComparison.Ordinal)
                && package != PolicyContext.PlayStorePackage
                && package != PolicyContext.SettingsPackage
                && !mustRun.Contains(package))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>"Back at 4:15 pm", "Back tomorrow at 5:00 am", or while it's on its way "Back in 4 min 32 sec".</summary>
    public static string Line(HiddenApp app, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (app.BroughtBackAt is not null)
        {
            var left = app.BackAt - now;
            return $"Back in {Quantities.Clip(left < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : left)}";
        }

        var back = TimeZoneInfo.ConvertTime(app.Until, zone);
        var tomorrow = back.Date > TimeZoneInfo.ConvertTime(now, zone).Date;
        return $"Back {(tomorrow ? "tomorrow " : string.Empty)}at {TimeFormats.Clock12(app.Until, zone)}";
    }

    public static string Meta(int hidden) => hidden == 0 ? "None" : Quantities.Count(hidden, "app");

    public static DateOnly DayOf(DateTimeOffset at, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime - DayTurns.ToTimeSpan());

    private static DateTimeOffset NextTurn(DateTimeOffset at, TimeZoneInfo zone)
    {
        var turn = DayOf(at, zone).AddDays(1).ToDateTime(DayTurns);
        return new DateTimeOffset(turn, zone.GetUtcOffset(turn));
    }

    private HiddenForNow With(string package, Func<HiddenApp, HiddenApp> change) =>
        this with { Apps = Apps.Select(app => app.Package == package ? change(app) : app).ToList() };
}

/// <summary>How <see cref="HiddenForNow"/> is kept on the phone. Absent or garbled reads as nothing hidden.</summary>
public static class HiddenForNowCodec
{
    public static string Write(HiddenForNow hidden) => JsonSerializer.Serialize(hidden);

    public static HiddenForNow Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return HiddenForNow.Empty;
        }

        try
        {
            return JsonSerializer.Deserialize<HiddenForNow>(json) is { Counts: not null, Apps: not null } read ? read : HiddenForNow.Empty;
        }
        catch (JsonException)
        {
            return HiddenForNow.Empty;
        }
    }
}
