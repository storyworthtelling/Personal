namespace Hardcover.Domain.Policy;

/// <summary>
/// Every runtime permission the device owner grants, in one table (H44). A device-owner grant needs no dialog
/// (unusable on the locked phone), survives a reinstall through the silent update channel, and pins the grant
/// against Android resetting unused apps' permissions.
/// </summary>
public static class PermissionGrantTable
{
    public static IReadOnlyList<PermissionGrant> For(PolicyProfile profile) => profile switch
    {
        PolicyProfile.Owner => Owner,
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "No grant table is written for this profile."),
    };

    private static readonly IReadOnlyList<PermissionGrant> Owner =
    [
        // Post reads and writes the text and call stores (READ_SMS and the call log are hard-restricted: the
        // installer only whitelists them, so they still have to be granted), saves senders to Contacts, leaves
        // its own number out of a group, hears a call end (P14 B7) and sends a plain text when the bridge is down.
        new(PolicyContext.CommunicationPackage, PolicyContext.ReadSmsPermission),
        new(PolicyContext.CommunicationPackage, PolicyContext.ReadCallLogPermission),
        new(PolicyContext.CommunicationPackage, PolicyContext.WriteCallLogPermission),
        new(PolicyContext.CommunicationPackage, PolicyContext.WriteContactsPermission),
        new(PolicyContext.CommunicationPackage, PolicyContext.ReadPhoneNumbersPermission),
        new(PolicyContext.CommunicationPackage, PolicyContext.ReadPhoneStatePermission),
        new(PolicyContext.CommunicationPackage, PolicyContext.SendSmsPermission),
        // Flyleaf switches Bluetooth from Settings' Connectivity group and answers a ringing call from its own screen.
        new(PolicyContext.LauncherPackage, "android.permission.BLUETOOTH_CONNECT"),
        new(PolicyContext.LauncherPackage, "android.permission.ANSWER_PHONE_CALLS"),
        // Hardcover scans for saved networks for the hotspot gate (H15), in the background too.
        new(PolicyContext.HardcoverPackage, "android.permission.ACCESS_FINE_LOCATION"),
        new(PolicyContext.HardcoverPackage, "android.permission.ACCESS_BACKGROUND_LOCATION"),
    ];
}
