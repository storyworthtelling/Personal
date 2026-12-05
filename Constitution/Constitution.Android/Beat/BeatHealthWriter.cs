using Android.Content;
using Android.Health.Connect;
using Android.Health.Connect.DataTypes;
using Android.Health.Connect.DataTypes.Units;
using Android.OS;
using Android.Runtime;
using Constitution.Infrastructure.Beat;
using JavaClass = Java.Lang.Class;
using JavaInstant = Java.Time.Instant;
using JavaObject = Java.Lang.Object;
using JavaZoneOffset = Java.Time.ZoneOffset;

namespace Constitution.Beat;

/// <summary>
/// Writes a session from the wrist to this phone's Health Connect (P14 D2, A66) through the platform's own
/// <see cref="HealthConnectManager"/>: an exercise session, its heart rate, its distance and its step cadence, inserted in one call,
/// each named by a client record id (<see cref="BeatHealthRecords.ClientId"/>) so a write tried again is the same record. It only
/// inserts: nothing already in Health Connect is read, changed or removed. Every type and member below was read out of
/// <c>Microsoft.Android.Ref.36</c>'s <c>Mono.Android.dll</c> metadata before it was written.
///
/// <para>It answers and never throws: a refused permission is <see cref="BeatHealthWrite.Denied"/>, no Health Connect is
/// <see cref="BeatHealthWrite.Unsupported"/>, anything else is <see cref="BeatHealthWrite.Failed"/>, and the session waits in the
/// store. Built, device check pending: no write has met a phone.</para>
/// </summary>
internal sealed class BeatHealthWriter(Context context) : IBeatHealthWriter
{
    // One thread is plenty: writes are awaited one at a time, and the callback only completes a task.
    private static readonly Lazy<Java.Util.Concurrent.IExecutorService> Executor =
        new(Java.Util.Concurrent.Executors.NewSingleThreadExecutor()!);

    public async Task<BeatHealthWrite> WriteAsync(BeatHealthRecords records, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (context.GetSystemService(Context.HealthconnectService) is not HealthConnectManager manager)
        {
            return BeatHealthWrite.Unsupported;
        }

        var receiver = new InsertReceiver();
        try
        {
            manager.InsertRecords(Build(records), Executor.Value, receiver);
        }
        catch (Java.Lang.SecurityException)
        {
            return BeatHealthWrite.Denied;
        }
        catch (Java.Lang.Exception)
        {
            // The platform refused the call itself (a record it would not take); the session waits and is tried with the next.
            return BeatHealthWrite.Failed;
        }

        using (cancellationToken.Register(receiver.Cancel))
        {
            try
            {
                return await receiver.Done.ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                // Health Connect did not answer within its share of the turn: the session is kept and waits, tried with the next.
                return BeatHealthWrite.Failed;
            }
        }
    }

    private static List<Record> Build(BeatHealthRecords records)
    {
        var start = Instant(records.Start);
        var end = Instant(records.End);
        var startOffset = JavaZoneOffset.OfTotalSeconds((int)records.Start.Offset.TotalSeconds)!;
        var endOffset = JavaZoneOffset.OfTotalSeconds((int)records.End.Offset.TotalSeconds)!;

        var built = new List<Record>
        {
            new ExerciseSessionRecord.Builder(Metadata(records, "Session"), start, end, (ExerciseSessionTypeEnum)records.ExerciseType)
                .SetStartZoneOffset(startOffset)!
                .SetEndZoneOffset(endOffset)!
                .Build()!,
        };

        if (records.Heart.Count > 0)
        {
            var samples = records.Heart.Select(sample => new HeartRateRecord.HeartRateSample(sample.Bpm, Instant(sample.At))).ToList();
            built.Add(new HeartRateRecord.Builder(Metadata(records, "Heart"), start, end, samples)
                .SetStartZoneOffset(startOffset)!
                .SetEndZoneOffset(endOffset)!
                .Build()!);
        }

        if (records.Metres is { } metres)
        {
            built.Add(new DistanceRecord.Builder(Metadata(records, "Distance"), start, end, Length.FromMeters(metres)!)
                .SetStartZoneOffset(startOffset)!
                .SetEndZoneOffset(endOffset)!
                .Build()!);
        }

        if (records.Cadence.Count > 0)
        {
            var samples = records.Cadence.Select(sample => new StepsCadenceRecord.StepsCadenceRecordSample(sample.PerMinute, Instant(sample.At))).ToList();
            built.Add(new StepsCadenceRecord.Builder(Metadata(records, "Cadence"), start, end, samples)
                .SetStartZoneOffset(startOffset)!
                .SetEndZoneOffset(endOffset)!
                .Build()!);
        }

        return built;
    }

    private static Metadata Metadata(BeatHealthRecords records, string part) =>
        new Metadata.Builder().SetClientRecordId(records.ClientId(part))!.Build()!;

    private static JavaInstant Instant(DateTimeOffset at) => JavaInstant.OfEpochMilli(at.ToUnixTimeMilliseconds())!;

    // The platform answers on the executor's thread; this only completes a task and never touches a value.
    private sealed class InsertReceiver : JavaObject, IOutcomeReceiver
    {
        private readonly TaskCompletionSource<BeatHealthWrite> done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<BeatHealthWrite> Done => done.Task;

        public void Cancel() => done.TrySetCanceled();

        public void OnResult(JavaObject? result) => done.TrySetResult(BeatHealthWrite.Written);

        public void OnError(JavaObject? error)
        {
            // The platform hands the Throwable over as a plain Java object, so it is cast by asking Java, not by a C# pattern.
            var kind = error is not null && JavaClass.FromType(typeof(HealthConnectException)).IsInstance(error)
                ? error.JavaCast<HealthConnectException>().ErrorCode
                : (HealthConnectExceptionErrorReason?)null;
            done.TrySetResult(kind switch
            {
                HealthConnectExceptionErrorReason.Security => BeatHealthWrite.Denied,
                HealthConnectExceptionErrorReason.UnsupportedOperation => BeatHealthWrite.Unsupported,
                _ => BeatHealthWrite.Failed,
            });
        }
    }
}
