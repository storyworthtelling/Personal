using Android.Media;

namespace Score;

/// <summary>
/// Decodes a song's audio through the platform's own codec, straight off the stream it is read from: nothing is written to
/// disk. Hidden-track detection (<see cref="AudioLevelReader"/>) and tempo listening (<see cref="DriveTempoListener"/>) each
/// keep only what they work out from the sound.
/// </summary>
internal static class AudioDecoder
{
    private const int TimeoutMicroseconds = 10_000;

    /// <summary>
    /// Hands over the decoded sound a buffer at a time as 16-bit little-endian samples, channels interleaved, with the rate
    /// and channel count they are really in. Returns false when the stream holds no audio.
    /// </summary>
    /// <param name="from">Where to start; the nearest earlier point the codec can start at.</param>
    /// <param name="length">How much to decode, or null for the rest.</param>
    public static bool Decode(
        System.IO.Stream stream, TimeSpan from, TimeSpan? length, Action<byte[], int, int> onSound, CancellationToken cancellationToken)
    {
        using var dataSource = new StreamMediaDataSource(stream);
        using var extractor = new MediaExtractor();
        extractor.SetDataSource(dataSource);

        var format = SelectAudio(extractor);
        if (format is null)
        {
            return false;
        }

        if (from > TimeSpan.Zero)
        {
            extractor.SeekTo((long)from.TotalMicroseconds, MediaExtractorSeekTo.PreviousSync);
        }

        // What it comes out in can differ from what the file says of itself (HE-AAC doubles the rate), so it is asked again
        // once the codec says its format has changed.
        var rate = format.GetInteger(MediaFormat.KeySampleRate);
        var channels = format.GetInteger(MediaFormat.KeyChannelCount);
        var until = length is null ? long.MaxValue : (long)(from + length.Value).TotalMicroseconds;

        using var codec = MediaCodec.CreateDecoderByType(format.GetString(MediaFormat.KeyMime)!)!;
        codec.Configure(format, null, null, MediaCodecConfigFlags.None);
        codec.Start();
        try
        {
            var info = new MediaCodec.BufferInfo();
            var inputDone = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                inputDone = inputDone || FeedInput(extractor, codec, until);

                var index = codec.DequeueOutputBuffer(info, TimeoutMicroseconds);
                if (index == (int)MediaCodecInfoState.OutputFormatChanged)
                {
                    rate = codec.OutputFormat.GetInteger(MediaFormat.KeySampleRate);
                    channels = codec.OutputFormat.GetInteger(MediaFormat.KeyChannelCount);
                }
                if (index < 0)
                {
                    continue;
                }

                if (info.Size > 0)
                {
                    var sound = new byte[info.Size];
                    var buffer = codec.GetOutputBuffer(index)!;
                    buffer.Position(info.Offset);
                    buffer.Limit(info.Offset + info.Size);
                    buffer.Get(sound);
                    onSound(sound, rate, channels);
                }

                codec.ReleaseOutputBuffer(index, render: false);
                if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0)
                {
                    break;
                }
            }
        }
        finally
        {
            codec.Stop();
        }

        return true;
    }

    private static MediaFormat? SelectAudio(MediaExtractor extractor)
    {
        for (var i = 0; i < extractor.TrackCount; i++)
        {
            var candidate = extractor.GetTrackFormat(i)!;
            if (candidate.GetString(MediaFormat.KeyMime)?.StartsWith("audio/") == true)
            {
                extractor.SelectTrack(i);
                return candidate;
            }
        }

        return null;
    }

    // Returns true once the decoder has been handed its last sample.
    private static bool FeedInput(MediaExtractor extractor, MediaCodec codec, long until)
    {
        var index = codec.DequeueInputBuffer(TimeoutMicroseconds);
        if (index < 0)
        {
            return false;
        }

        var size = extractor.SampleTime > until ? -1 : extractor.ReadSampleData(codec.GetInputBuffer(index)!, 0);
        if (size < 0)
        {
            codec.QueueInputBuffer(index, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
            return true;
        }

        codec.QueueInputBuffer(index, 0, size, extractor.SampleTime, MediaCodecBufferFlags.None);
        extractor.Advance();
        return false;
    }
}
