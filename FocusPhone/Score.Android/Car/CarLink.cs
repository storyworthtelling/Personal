using AndroidX.Media3.Common;
using Codex.Domain.Car;

namespace Score;

/// <summary>What Score's player holds as the car shows it: an episode carries its feed, a song doesn't.</summary>
internal sealed record CarNow(
    string MediaId, string Title, string? Artist, string? Album, string? FeedId, TimeSpan Position, TimeSpan Duration,
    bool Playing, bool Loading, float Speed, bool Shuffles, bool Shuffled, bool HasNext, bool Failed)
{
    public static readonly CarNow Nothing = new(
        string.Empty, string.Empty, null, null, null, TimeSpan.Zero, TimeSpan.Zero, false, false, 1, false, false, false, false);

    public bool Holds => MediaId.Length > 0;

    public CarSide Side => FeedId is null ? CarSide.Music : CarSide.Podcasts;
}

/// <summary>Score's playback service as the car reaches it, on the service's own thread, which is the main one.</summary>
internal interface ICarPlayer
{
    CarNow Now();

    /// <summary>Writes down where the run playing has got to, before another takes its place.</summary>
    void SavePlace();

    void SetSpeed(float speed);

    void SetShuffle(bool on);
}

/// <summary>
/// The way between the playback service and <see cref="CarService"/>, both of them Score's and on the main thread: the
/// service says when something about its players changed, and the car reads what it holds now. Main thread only.
/// </summary>
internal static class CarLink
{
    public static event Action? Changed;

    public static ICarPlayer? Player { get; private set; }

    public static void Attach(ICarPlayer player)
    {
        Player = player;
        Tell();
    }

    public static void Detach(ICarPlayer player)
    {
        if (ReferenceEquals(Player, player))
        {
            Player = null;
            Tell();
        }
    }

    public static void Tell() => Changed?.Invoke();
}

/// <summary>Tells the car of every change on one of the service's players, once a batch.</summary>
internal sealed class CarWatch : Java.Lang.Object, IPlayerListener
{
    public void OnEvents(IPlayer? player, PlayerEvents? events) => CarLink.Tell();
}
