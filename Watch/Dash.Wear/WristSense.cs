using Android.Content;
using Android.Hardware;
using Watch.Domain.Touch;

namespace Dash.Wear;

/// <summary>
/// Whether the watch is on a wrist now (Phase 2, release 1: the watch buzzes only while it's worn), read once from the
/// platform's low-latency off-body sensor. An on-change sensor reports its state as a listener registers, so the first
/// reading is the answer; it is waited for briefly, the listener is let go whatever came, and a watch with no such sensor,
/// or one that said nothing in time, is an unknown wrist, which still buzzes (<see cref="WristReading"/>). Needs no
/// permission. Never on the main thread.
/// </summary>
internal static class WristSense
{
    /// <summary>How long the first reading may take.</summary>
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(1);

    public static Wrist Read(Context context)
    {
        try
        {
            if (context.GetSystemService(Context.SensorService) is not SensorManager sensors
                || sensors.GetDefaultSensor(SensorType.LowLatencyOffbodyDetect, true) is not { } sensor)
            {
                return Wrist.Unknown;
            }

            var reading = new Reading();
            if (!sensors.RegisterListener(reading, sensor, SensorDelay.Normal))
            {
                return Wrist.Unknown;
            }
            try
            {
                reading.Heard.Wait(Wait);
            }
            finally
            {
                sensors.UnregisterListener(reading);
            }
            return WristReading.From(reading.Value);
        }
        catch (Java.Lang.Exception failure)
        {
            DashLog.Quiet("DASH the wrist couldn’t be read", failure);
            return Wrist.Unknown;
        }
    }

    private sealed class Reading : Java.Lang.Object, ISensorEventListener
    {
        public ManualResetEventSlim Heard { get; } = new(false);

        public float? Value { get; private set; }

        public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy)
        {
        }

        public void OnSensorChanged(SensorEvent? e)
        {
            if (Heard.IsSet || e?.Values is not { Count: > 0 } values)
            {
                return;
            }
            Value = values[0];
            Heard.Set();
        }
    }
}
