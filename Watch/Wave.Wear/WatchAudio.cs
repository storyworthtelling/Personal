using Android.Content;
using Android.Media;
using Watch.Domain.Wave;

namespace Wave.Wear;

/// <summary>
/// The watch's own audio (A19, A20): whether headphones are connected (the one paired to the headphones plays), and the
/// music stream's volume as the wire's level, which the crown sets and the wave's height shows.
/// </summary>
internal static class WatchAudio
{
    // Outputs a person listens through privately: Bluetooth (classic or LE), wired and USB headsets, hearing aids.
    private static readonly AudioDeviceType[] Private =
    [
        AudioDeviceType.BluetoothA2dp, AudioDeviceType.BleHeadset, AudioDeviceType.BleSpeaker, AudioDeviceType.BleBroadcast,
        AudioDeviceType.WiredHeadphones, AudioDeviceType.WiredHeadset, AudioDeviceType.UsbHeadset, AudioDeviceType.HearingAid,
    ];

    public static bool Headphones(Context context) =>
        Manager(context)?.GetDevices(GetDevicesTargets.Outputs)?.Any(device => Private.Contains(device.Type)) ?? false;

    public static int Level(Context context)
    {
        var manager = Manager(context);
        return manager is null ? WaveVolume.Middle : WaveVolume.LevelOf(manager.GetStreamVolume(Android.Media.Stream.Music), manager.GetStreamMaxVolume(Android.Media.Stream.Music));
    }

    public static void SetLevel(Context context, int level)
    {
        var manager = Manager(context);
        manager?.SetStreamVolume(Android.Media.Stream.Music, WaveVolume.IndexFor(level, manager.GetStreamMaxVolume(Android.Media.Stream.Music)), VolumeNotificationFlags.RemoveSoundAndVibrate);
    }

    private static AudioManager? Manager(Context context) => context.GetSystemService(Context.AudioService) as AudioManager;
}
