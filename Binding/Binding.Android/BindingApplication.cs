using Android.App;
using Android.Runtime;
using Binding.Domain;
using Binding.Domain.Diagnostics;
using Binding.Infrastructure.Things;
using Codex.Ui;
using Codex.Ui.Http;
using Codex.Ui.Voice;

namespace Binding;

/// <summary>
/// Application entry point: the log loop first, then the one desk every page asks about the house's things. Android's own backup is
/// off, since it would copy the list of the household's things to Google.
/// </summary>
[Application(Name = BindingIdentity.ApplicationName, Icon = "@mipmap/appicon", RoundIcon = "@mipmap/appicon_round", Label = "Binding", AllowBackup = false)]
public class BindingApplication : Application
{
    public const string ThingsTag = "Things"; // not copy: a log source

    public BindingApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    public static ThingDesk Things { get; private set; } = null!;

    public static SmartLife SmartLife { get; private set; } = null!;

    public override void OnCreate()
    {
        base.OnCreate();
        // The phone is read from the vault's ownership at each upload, since Binding runs on both adults' phones.
        HeadDiagnostics.Install(this, new HeadSetup(
            "Binding", "binding", BindingKeyActions.SendLogsNow,
            new VoiceGoogleAccount().GetAccessToken, () => VoiceGoogleAccount.IsSignedIn, Phone: null));
        var vault = new SecretsVaultAccess(new VoiceGoogleAccount().GetAccessToken, "Binding").Service;
        SmartLife = new SmartLife(
            Path.Combine(FilesDir!.AbsolutePath, BindingIdentity.SmartLifeFile), () => vault, HeadHttp.Shared, log: HeadLog.Trail(ThingsTag));
        Things = new ThingDesk(
            new WifiRoads(SmartLife.KeyFor, line => HeadLog.Warn(ThingsTag, line)),
            new ThingBookFile(Path.Combine(FilesDir!.AbsolutePath, BindingIdentity.ThingsFile), line => HeadLog.Warn(ThingsTag, line)),
            log: Say, newKeys: SmartLife.LookForKeysAsync);
        MeetVault();
    }

    /// <summary>Brings keys the other phone was given, or that this one had before a reset. The vault's trouble is in its own log line.</summary>
    public static void MeetVault()
    {
        if (VoiceGoogleAccount.IsSignedIn && !string.IsNullOrEmpty(VaultPassphraseStore.Passphrase))
        {
            _ = Task.Run(() => SmartLife.MeetVaultAsync(CancellationToken.None));
        }
    }

    // What was missed, refused or slow is a warning; the rest is the week's record.
    private static void Say(string line)
    {
        if (line.StartsWith("MISSED", StringComparison.Ordinal) || line.StartsWith("REFUSED", StringComparison.Ordinal)
            || line.StartsWith("SLOW", StringComparison.Ordinal))
        {
            HeadLog.Warn(ThingsTag, line);
        }
        else
        {
            HeadLog.Info(ThingsTag, line);
        }
    }
}
