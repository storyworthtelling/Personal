using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Watch.Domain.Kit;

namespace Watch.Domain.Wave;

/// <summary>
/// What the Now playing tile shows (P14 C5, W-6.1.7, A72; mock: Tile: Now playing): the title under the wave, where it plays
/// (<paramref name="Where"/>: this watch, your phone, or that it needs the phone), how far through it is (the bright part), how
/// loud (the wave's height), whether it plays (a still line when not) or is dimmed, and, with nothing to show, the one sentence
/// that says why. Never a count, an artist, a time or a service (A73).
/// </summary>
public sealed record WaveTileFace(string? Title, string? Where, double Progress, int Volume, bool Playing, bool Flat, bool Dim, string? Sentence)
{
    /// <summary>The tile as TalkBack reads it: the title and where it plays, or the sentence.</summary>
    public string Description =>
        Sentence ?? string.Join(", ", new[] { Title, Where }.Where(words => !string.IsNullOrEmpty(words)));
}

/// <summary>
/// The Now playing tile's pure half (P14 C5, W-6.1.7, A72): Now playing's own decision (<see cref="NowPlayingScreen"/>) drawn
/// glyph-led, as the mock draws it, the sine the player. A tap on the wave pauses or plays, as on Now playing
/// (<see cref="WaveTaps"/>); a tap anywhere else opens Now playing. The tile gathers no library: a title not yet held is left
/// off rather than said to be on its way, since the tile would say so for ever.
/// </summary>
public static class NowPlayingTile
{
    /// <summary>The tap that opens Now playing, by its id.</summary>
    public const string OpenId = "open"; // not copy: a clickable's id

    // A tap on the wave, by an id carrying the drawn picture's version, so the request it brings is acted on once.
    private const string TogglePrefix = "toggle."; // not copy: a clickable's id

    // The bright part is drawn to a hundredth: finer would draw a new picture every second for nothing.
    private const double Steps = 100;

    /// <summary>How long the system may keep the tile while something plays, so the bright part moves on.</summary>
    public static readonly TimeSpan PlayingFreshness = TimeSpan.FromMinutes(1);

    /// <summary>How long it may keep it otherwise; a play or a pause on the watch asks sooner.</summary>
    public static readonly TimeSpan RestingFreshness = TimeSpan.FromMinutes(15);

    public static WaveTileFace Of(NowPlayingFace face)
    {
        var where = face.Dim ? WaveWords.NeedsPhone : face.From switch
        {
            ShownFrom.Watch => WaveWords.OnThisWatch,
            ShownFrom.Phone => WaveWords.OnYourPhone,
            _ => null,
        };
        var sentence = face.Sentence == WaveWords.Finding ? null : face.Sentence;
        var playing = face.Now is { Playing: true } && face.From is ShownFrom.Watch or ShownFrom.Phone;
        return new WaveTileFace(face.Title, face.From == ShownFrom.Nothing ? null : where, face.Progress, face.Volume, playing, face.Flat, face.Dim, sentence);
    }

    /// <summary>What a tap on the wave comes to: Now playing's own tap on its middle.</summary>
    public static WaveAct? Toggle(WaveScene scene, NowPlayingFace face, string act) => WaveTaps.Tap(scene, face, WaveTarget.PlayPause, act);

    /// <summary>
    /// Whether the wave's tap opens Now playing instead of acting from the tile (the release C fix round, finding 6): a tap that
    /// would start the watch's player while it isn't running, since Android refuses a service started with nothing in front.
    /// </summary>
    public static bool TapOpens(WaveAct? toggle, bool playerUp) => toggle is StartHere && !playerUp;

    /// <summary>The wave's tap for a picture of this version.</summary>
    public static string ToggleId(string version) => TogglePrefix + version;

    /// <summary>Whether the tap a request brings is a tap on the wave not yet acted on (<paramref name="handled"/>, the last one that was).</summary>
    public static bool IsToggle(string? clicked, string? handled) =>
        clicked is not null && clicked.StartsWith(TogglePrefix, StringComparison.Ordinal) && clicked.Length > TogglePrefix.Length
        && !string.Equals(clicked, handled, StringComparison.Ordinal);

    public static TimeSpan Freshness(WaveTileFace face) => face.Playing ? PlayingFreshness : RestingFreshness;

    /// <summary>The wave's height for the face's volume, as Now playing draws it.</summary>
    public static double Amplitude(WaveTileFace face) => WaveVolume.AmplitudeFor(face.Volume);

    /// <summary>
    /// The picture's version, which the system keeps the drawn tile by: a digest, so it changes with what is drawn (the bright
    /// part to a hundredth), the wave's colour and the screen's size, and carries none of it.
    /// </summary>
    public static string Version(WaveTileFace face, int glyphArgb, int width, int height)
    {
        var drawn = string.Join(
            '\n',
            face.Title ?? string.Empty,
            face.Where ?? string.Empty,
            face.Sentence ?? string.Empty,
            Math.Round(face.Progress * Steps).ToString(CultureInfo.InvariantCulture),
            face.Volume.ToString(CultureInfo.InvariantCulture),
            face.Flat ? "flat" : "wave",
            face.Dim ? "dim" : "lit",
            glyphArgb.ToString(CultureInfo.InvariantCulture),
            width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(drawn));
        return "t" + Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
