using Hardcover.Domain.Policy;

namespace Hardcover.Tests.Policy;

/// <summary>
/// H44: every runtime permission the device owner grants, in one table. Spelled out here so a new grant is a
/// decision made in review, not a line added to a policy manager.
/// </summary>
public class PermissionGrantTableTests
{
    [Fact]
    public void TheOwnersGrantsAreExactlyThese()
    {
        const string post = PolicyContext.CommunicationPackage;
        const string flyleaf = PolicyContext.LauncherPackage;
        const string hardcover = PolicyContext.HardcoverPackage;

        Assert.Equal(
        [
            new PermissionGrant(post, "android.permission.READ_SMS"),
            new PermissionGrant(post, "android.permission.READ_CALL_LOG"),
            new PermissionGrant(post, "android.permission.WRITE_CALL_LOG"),
            new PermissionGrant(post, "android.permission.WRITE_CONTACTS"),
            new PermissionGrant(post, "android.permission.READ_PHONE_NUMBERS"),
            new PermissionGrant(post, "android.permission.READ_PHONE_STATE"),
            new PermissionGrant(post, "android.permission.SEND_SMS"),
            new PermissionGrant(flyleaf, "android.permission.BLUETOOTH_CONNECT"),
            new PermissionGrant(flyleaf, "android.permission.ANSWER_PHONE_CALLS"),
            new PermissionGrant(hardcover, "android.permission.ACCESS_FINE_LOCATION"),
            new PermissionGrant(hardcover, "android.permission.ACCESS_BACKGROUND_LOCATION"),
        ], PermissionGrantTable.For(PolicyProfile.Owner));
    }

    [Fact]
    public void FlyleafIsNoLongerGrantedLocation()
    {
        // The hotspot gate's scan moves with the gate (H15, H44).
        Assert.DoesNotContain(PermissionGrantTable.For(PolicyProfile.Owner),
            grant => grant.Package == PolicyContext.LauncherPackage && grant.Permission.Contains("LOCATION", StringComparison.Ordinal));
    }
}
