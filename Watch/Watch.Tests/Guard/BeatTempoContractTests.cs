using System.Text.RegularExpressions;
using Watch.Domain;

namespace Watch.Tests.Guard;

/// <summary>
/// <c>beat/tempo</c>, Beat telling Wave the beat on the one watch (P14 D4, W-7.1.6, PC3), held to the suite's cross-app contract
/// rule (CLAUDE.md, "Cross-app contracts"; RepoGuards' <c>ContractPermissionsTests</c>, which reads the phone heads only). Two
/// Android rules make a half-wired contract fail with no error anywhere: a broadcast sent under P reaches only a receiver whose
/// app holds P, and a component guarded by P accepts only a caller holding it. So each watch head keeps the permissions it takes
/// part in in one <c>ContractPermissions.cs</c> that declares them at signature level and requests them; the receiver is an
/// explicit component under its frozen name, guarded by the permission; the sender names that component, sends under the
/// permission, checks first and carries an integer <c>v</c>; and the receiver reads <c>v</c> first and logs the contract and
/// the outcome only.
/// </summary>
public class BeatTempoContractTests
{
    // Every watch contract: (head folder, the WatchIdentity constant both ends name). A watch head that sends or receives under a
    // permission and isn't here fails EveryWatchBroadcastIsInTheTable.
    public static readonly (string Head, string Constant)[] Contracts =
    [
        ("Beat.Wear", "WatchIdentity.BeatTempoPermission"),
        ("Wave.Wear", "WatchIdentity.BeatTempoPermission"),
    ];

    private static string Head(params string[] parts) => Path.Combine([WatchFiles.RepoRoot(), "Watch", .. parts]);

    private static string Code(string path) => Regex.Replace(File.ReadAllText(path), @"///.*|//.*", string.Empty);

    private static IEnumerable<string> Sources(string head) =>
        Directory.EnumerateFiles(Head(head), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path));

    public static IEnumerable<object[]> Rows() => Contracts.Select(row => new object[] { row.Head, row.Constant });

    [Fact]
    public void ThePermissionIsSignatureLevelAndWavesOwn()
    {
        Assert.Equal("com.storyworthtelling.focusphone.audio.RECEIVE_BEAT_TEMPO", WatchIdentity.BeatTempoPermission);
        Assert.Equal(2, Contracts.Select(row => row.Head).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void EachEndDeclaresAndRequestsThePermission(string head, string constant)
    {
        var file = Head(head, "ContractPermissions.cs");
        Assert.True(File.Exists(file), $"{head} has no ContractPermissions.cs.");
        var code = Code(file);

        Assert.Contains($"[assembly: Permission(Name = {constant}, ProtectionLevel = Protection.Signature)]", code, StringComparison.Ordinal);
        Assert.Contains($"[assembly: UsesPermission(Name = {constant})]", code, StringComparison.Ordinal);

        // Only that file declares or requests a contract permission.
        var elsewhere = Sources(head).Where(path => path != file && Code(path).Contains(constant, StringComparison.Ordinal)
            && Regex.IsMatch(Code(path), @"\[assembly:\s*(Uses)?Permission\(")).ToList();
        Assert.Empty(elsewhere);
    }

    [Fact]
    public void WavesReceiverIsTheExplicitComponentGuardedByThePermission()
    {
        var receiver = Code(Head("Wave.Wear", "BeatTempoReceiver.cs"));

        Assert.Matches(@"\[BroadcastReceiver\(\s*Name = WatchIdentity\.BeatTempoReceiverName,\s*Exported = true,[^\]]*Permission = WatchIdentity\.BeatTempoPermission\)\]", receiver);
        Assert.Contains("[IntentFilter([WatchIdentity.BeatTempoAction])]", receiver, StringComparison.Ordinal);
        Assert.Contains("GetIntExtra(WatchIdentity.BeatTempoVersionExtra, 0)", receiver, StringComparison.Ordinal);
        Assert.Contains("GetIntExtra(WatchIdentity.BeatTempoBeatExtra, TempoCue.Missing)", receiver, StringComparison.Ordinal);
        Assert.Contains("TempoCue.Read(", receiver, StringComparison.Ordinal);
        Assert.Contains("WaveLogLines.BeatTempo(", receiver, StringComparison.Ordinal);
    }

    [Fact]
    public void BeatsCourierNamesTheComponentSendsUnderThePermissionAndChecksFirst()
    {
        var courier = Code(Head("Beat.Wear", "TempoCourier.cs"));

        Assert.Contains("SetClassName(WatchIdentity.WavePackage, WatchIdentity.BeatTempoReceiverName)", courier, StringComparison.Ordinal);
        Assert.Contains("SetAction(WatchIdentity.BeatTempoAction)", courier, StringComparison.Ordinal);
        Assert.Contains("PutExtra(WatchIdentity.BeatTempoVersionExtra, TempoCue.Version)", courier, StringComparison.Ordinal);
        Assert.Contains("PutExtra(WatchIdentity.BeatTempoBeatExtra,", courier, StringComparison.Ordinal);
        Assert.Contains("SendBroadcast(intent, WatchIdentity.BeatTempoPermission)", courier, StringComparison.Ordinal);
        Assert.Contains("TempoCue.Before(", courier, StringComparison.Ordinal);
        Assert.Contains("CheckSelfPermission(WatchIdentity.BeatTempoPermission)", courier, StringComparison.Ordinal);
    }

    [Fact]
    public void BeatCanSeeWave()
    {
        // Android 11's package visibility: without the query, Beat would read Wave as never installed and never send.
        var manifest = File.ReadAllText(Head("Beat.Wear", "Properties", "AndroidManifest.xml"));

        Assert.Matches($@"<queries>\s*<package android:name=""{Regex.Escape(WatchIdentity.WavePackage)}"" />\s*</queries>", manifest);
    }

    [Fact]
    public void EveryWatchBroadcastIsInTheTable()
    {
        var heads = Directory.EnumerateDirectories(Head()).Select(Path.GetFileName).OfType<string>().Where(name => name.EndsWith(".Wear", StringComparison.Ordinal) || name == "Point.Installer");
        var sending = heads.Where(head => Sources(head).Any(path => Regex.IsMatch(Code(path), @"\bSendBroadcast\(|\[BroadcastReceiver\([^\]]*Permission ="))).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(Contracts.Select(row => row.Head).Distinct().Order(StringComparer.Ordinal), sending);
    }

    [Fact]
    public void BeatsSendIsTheOnlySend()
    {
        var sends = Sources("Beat.Wear").Where(path => Code(path).Contains("SendBroadcast(", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();

        Assert.Equal(["TempoCourier.cs"], sends);
    }
}
