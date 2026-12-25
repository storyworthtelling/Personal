using System.Text.RegularExpressions;
using Storyworthtelling.Updates;

namespace Hardcover.Tests.Guard;

/// <summary>
/// Release 2's promise, read from the head's source (plan §5): Hardcover installs and does nothing to the phone
/// until it is the device owner. Every DevicePolicyManager change sits in PolicyManager behind the owner check, the
/// app has no launcher entry and no backup, its admin receiver can take ownership, and the passphrase it is handed
/// is never written to a log.
/// </summary>
public class PassiveHeadTests
{
    private static string Android => RepoPaths.HardcoverAndroid;

    private static IEnumerable<string> Sources() =>
        Directory.EnumerateFiles(Android, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string Read(string file) => File.ReadAllText(Path.Combine(Android, file));

    // A call that changes the phone: dpm.Set…, dpm.Add…, dpm.Clear…, dpm.Reboot, dpm.Wipe…, dpm.Transfer…
    private static readonly Regex Changes = new(@"\bdpm\.(Set|Add|Clear|Reboot|Wipe|Transfer|Install|Uninstall|Lock)\w*\(");

    [Fact]
    public void OnlyThePolicyManagerChangesThePhone()
    {
        var offenders = Sources()
            .Where(f => Path.GetFileName(f) != "PolicyManager.cs" && Changes.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
        Assert.True(Changes.Matches(Read("PolicyManager.cs")).Count > 10, "the guard found no DevicePolicyManager calls to hold");
    }

    [Fact]
    public void EveryPolicyEntryChecksOwnershipFirst()
    {
        var text = Read("PolicyManager.cs");

        // The one public way in that changes anything, and it asks before it does.
        var entries = Regex.Matches(text, @"public static void (\w+)\(").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(["ApplyCurrentPolicy"], entries);
        var body = text[text.IndexOf("public static void ApplyCurrentPolicy(", StringComparison.Ordinal)..];
        var check = body.IndexOf("if (!IsDeviceOwner(context))", StringComparison.Ordinal);
        Assert.True(check >= 0 && check < body.IndexOf("Apply(context,", StringComparison.Ordinal),
            "ApplyCurrentPolicy must return before Apply when Hardcover is not the device owner");
        Assert.Contains("POLICY skipped: not owner", body, StringComparison.Ordinal);

        // Apply and every helper that changes the phone are private.
        Assert.DoesNotMatch(new Regex(@"(public|internal) static \w+ Apply\("), text);
    }

    [Fact]
    public void ThereIsNoLauncherEntry()
    {
        Assert.DoesNotContain(Sources(), f =>
        {
            var text = File.ReadAllText(f);
            return text.Contains("MainLauncher = true", StringComparison.Ordinal)
                || text.Contains("Intent.CategoryLauncher]", StringComparison.Ordinal)
                || text.Contains("Categories = [Intent.CategoryLauncher", StringComparison.Ordinal);
        });
    }

    [Fact]
    public void NothingIsBackedUp()
    {
        Assert.Contains("AllowBackup = false", Read("HardcoverApplication.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheAdminReceiverCanTakeOwnership()
    {
        Assert.Contains("<support-transfer-ownership />",
            File.ReadAllText(Path.Combine(Android, "Resources", "xml", "device_admin.xml")), StringComparison.Ordinal);
        var receiver = Read("HardcoverAdminReceiver.cs");
        Assert.Contains("@xml/device_admin", receiver, StringComparison.Ordinal);
        Assert.Contains("OnTransferOwnershipComplete", receiver, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyFlyleafCanOpenTheAdminScreen()
    {
        var admin = Read("AdminActivity.cs");
        Assert.Contains("Permission = HardcoverContract.OpenAdminPermission", admin, StringComparison.Ordinal);
        Assert.Contains("Permission = HardcoverContract.VaultHandoverPermission", Read("VaultHandoverReceiver.cs"), StringComparison.Ordinal);
        Assert.Contains("ReadPermission = HardcoverContract.ReadStatePermission", Read("HardcoverStateProvider.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePassphraseIsNeverLogged()
    {
        // No log call, on either end of the hand-over, names the passphrase.
        var logged = new Regex(@"(HeadLog|HeadDiagnostics)\.\w+\([^;]*([Pp]assphrase)[^;]*;");
        var files = Sources().Append(Path.Combine(RepoPaths.Root, "FocusPhone", "Flyleaf.Android", "HardcoverHandover.cs"));

        Assert.DoesNotContain(files, f => logged.IsMatch(File.ReadAllText(f)));
    }

    [Fact]
    public void ThePackageIsTheFrozenOne()
    {
        Assert.Contains($"<ApplicationId>{SuiteApps.HardcoverPackage}</ApplicationId>",
            File.ReadAllText(Path.Combine(Android, "Hardcover.Android.csproj")), StringComparison.Ordinal);
    }
}
