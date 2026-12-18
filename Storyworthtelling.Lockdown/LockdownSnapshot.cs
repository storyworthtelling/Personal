using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Storyworthtelling.Lockdown;

/// <summary>
/// What the device owner enforces that it cannot read back from the phone itself: the owner's choices and the
/// ratings it gathered. Written by Flyleaf while it holds the lockdown (Hardcover plan, release 1) and read by
/// Hardcover before the transfer, so the move loses nothing and a factory reset loses nothing either.
/// </summary>
/// <remarks>
/// What is deliberately not here: whether an Admin session is open or counting down (a session must never cross
/// to another app or another phone, which would loosen the lockdown), the hotspot gate's memory (ticks since
/// boot, rebuilt in two minutes) and the owner's shelf (Flyleaf's, not the lockdown's).
/// </remarks>
public sealed record LockdownSnapshot
{
    /// <summary>The shape this build writes. A file with a higher number is never written over.</summary>
    public const int CurrentSchema = 1;

    public int Schema { get; init; } = CurrentSchema;

    public DateTimeOffset WrittenAtUtc { get; init; }

    /// <summary>The Admin-mode delay the owner chose; null when they never changed it and the default applies.</summary>
    public TimeSpan? UnlockDelay { get; init; }

    /// <summary>Whether USB debugging has been locked down once (it is never opened again by the policy).</summary>
    public bool DebuggingLockedDown { get; init; }

    /// <summary>Whether the approved list was seeded from what was installed; a seeded list is never seeded again.</summary>
    public bool ApprovedAppsSeeded { get; init; }

    public IReadOnlyList<string> ApprovedApps { get; init; } = [];

    /// <summary>The apps the owner hard-suspended (Google's and the suite's own are never among them).</summary>
    public IReadOnlyList<string> SuspendedApps { get; init; } = [];

    /// <summary>The sites the owner added to Admin-mode Chrome's allowlist.</summary>
    public IReadOnlyList<string> SignInSites { get; init; } = [];

    /// <summary>The numeric Google account ids a wiped phone asks for.</summary>
    public IReadOnlyList<string> ResetProtectionAccounts { get; init; } = [];

    /// <summary>The Play rating book exactly as its own codec wrote it: this library does not read inside it.</summary>
    public JsonElement? PlayRatings { get; init; }

    /// <summary>Whatever a newer build wrote that this one does not know, kept and written back untouched.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; init; }
}

public enum LockdownReadStatus
{
    Read,

    /// <summary>The text is a snapshot written by a newer build; nothing is read from it.</summary>
    NewerSchema,

    /// <summary>The text is not a snapshot.</summary>
    Unreadable,
}

public sealed record LockdownRead(LockdownReadStatus Status, LockdownSnapshot? Snapshot);

/// <summary>The one way a <see cref="LockdownSnapshot"/> becomes text and back.</summary>
public static class LockdownSnapshotCodec
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>The snapshot as text, every list sorted and without repeats so two copies of one lockdown read the same.</summary>
    public static string Write(LockdownSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return JsonSerializer.Serialize(Normalise(snapshot), Options);
    }

    public static LockdownRead Read(string? text)
    {
        if (!TryParse(text, out var snapshot))
        {
            return new LockdownRead(LockdownReadStatus.Unreadable, null);
        }

        return snapshot!.Schema > LockdownSnapshot.CurrentSchema
            ? new LockdownRead(LockdownReadStatus.NewerSchema, null)
            : new LockdownRead(LockdownReadStatus.Read, Normalise(snapshot));
    }

    /// <summary>Whether the text is a snapshot from a newer build: the sealed file's test for a file it must not touch.</summary>
    public static bool IsNewerSchema(string? text) => Read(text).Status == LockdownReadStatus.NewerSchema;

    /// <summary>
    /// What the lockdown says, without when it was written: equal for two snapshots that would enforce the same,
    /// so an unchanged lockdown is not written again.
    /// </summary>
    public static string Fingerprint(LockdownSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var text = JsonSerializer.Serialize(Normalise(snapshot) with { WrittenAtUtc = default });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static bool TryParse(string? text, out LockdownSnapshot? snapshot)
    {
        snapshot = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }
            snapshot = document.RootElement.Deserialize<LockdownSnapshot>();
            return snapshot is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static LockdownSnapshot Normalise(LockdownSnapshot snapshot) => snapshot with
    {
        ApprovedApps = Tidy(snapshot.ApprovedApps),
        SuspendedApps = Tidy(snapshot.SuspendedApps),
        SignInSites = Tidy(snapshot.SignInSites),
        ResetProtectionAccounts = Tidy(snapshot.ResetProtectionAccounts),
    };

    // A list written as null by hand reads as empty, never as a missing lockdown.
    private static IReadOnlyList<string> Tidy(IReadOnlyList<string>? values) =>
        (values ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
}
