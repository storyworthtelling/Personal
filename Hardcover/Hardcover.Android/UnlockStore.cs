using System.Text.Json;
using Android.Content;
using Hardcover.Domain.Unlock;

namespace Hardcover;

/// <summary>
/// Persists the unlock state machine in device-protected storage so the
/// countdown is available before first unlock after a reboot and cannot be
/// lost to process death.
/// </summary>
public class UnlockStore
{
    private const string PreferencesName = "unlock";
    private const string DataKey = "unlockData";

    private readonly ISharedPreferences preferences;

    public UnlockStore(Context context)
    {
        var deviceProtected = context.CreateDeviceProtectedStorageContext()!;
        preferences = deviceProtected.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
    }

    /// <param name="lockdownDelay">The Admin delay in the lockdown Hardcover holds. A phone with no machine of its own
    /// yet (the first run after the transfer) starts locked at that delay, never at a shorter default.</param>
    public UnlockStateMachine LoadMachine(IClock clock, TimeSpan? lockdownDelay)
    {
        var json = preferences.GetString(DataKey, null);
        var data = json is null ? null : JsonSerializer.Deserialize<UnlockData>(json);
        if (data is null && lockdownDelay is { } delay)
        {
            data = new UnlockData(UnlockState.Locked, TimeSpan.Zero, clock.UtcNow, null, delay);
        }
        return new UnlockStateMachine(clock, data);
    }

    public void Save(UnlockStateMachine machine)
    {
        preferences.Edit()!
            .PutString(DataKey, JsonSerializer.Serialize(machine.Export()))!
            .Apply();
    }
}

public class SystemClockAdapter : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
