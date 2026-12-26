namespace Codex.Domain.Music;

/// <summary>
/// Whether a streaming player that stopped or started did it by itself. Apple's player runs in a page that hears the
/// phone take the sound away for a call or another app, and stops with nobody asking; Score has to follow, or its button
/// says Pause over silence. But the page's word lags a tap, so for a moment after Score asks for something what it says is
/// old news, and a song that hasn't sounded yet isn't paused.
/// </summary>
public sealed class PlaybackWish
{
    /// <summary>How long the player's word may be older than what Score last asked. Not evidenced on a device.</summary>
    public static readonly TimeSpan Settles = TimeSpan.FromSeconds(2);

    private DateTimeOffset askedAt = DateTimeOffset.MinValue;
    private bool sounded;

    public bool Playing { get; private set; }

    /// <summary>Another song is going in; what was last asked still stands.</summary>
    public void Load() => sounded = false;

    public void Ask(bool play, DateTimeOffset now)
    {
        Playing = play;
        askedAt = now;
    }

    /// <summary>What the player is now doing by itself, or null when it is doing what was asked.</summary>
    public bool? Observe(StreamEngineState state, DateTimeOffset now)
    {
        if (state == StreamEngineState.Playing)
        {
            sounded = true;
        }

        if (state == StreamEngineState.Loading || !sounded || now - askedAt < Settles
            || (state == StreamEngineState.Playing) == Playing)
        {
            return null;
        }

        Playing = state == StreamEngineState.Playing;
        return Playing;
    }
}
