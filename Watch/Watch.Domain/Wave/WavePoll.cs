namespace Watch.Domain.Wave;

/// <summary>
/// The screens' routine talk with Score (the release C fix round, finding 8), kept apart from <see cref="WaveLogLines"/>, whose
/// lines take no message: which messages are the poll and its answers, so their all-went-well lines go to logcat only.
/// </summary>
public static class WavePoll
{
    /// <summary>
    /// Whether a message is the screens' routine talk (the release C fix round, finding 8): the asks Now playing makes every few
    /// seconds while on screen (the queues, the position, the settings) and the position reports the player makes as it goes.
    /// Their lines that say all went well go to logcat only, so the weekly record holds what the owner did and what failed.
    /// </summary>
    public static bool Is(WaveMessage message) => message is QueueAsk or PositionAsk or SettingsAsk or WavePosition;

    /// <summary>Whether a message heard on the wrist is Score's answer to that routine talk: a queue, a position or the settings.</summary>
    public static bool Answers(WaveMessage message) => message is WaveQueue or WavePosition or WaveSettings;
}
