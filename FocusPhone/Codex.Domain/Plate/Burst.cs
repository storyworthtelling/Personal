namespace Codex.Domain.Plate;

/// <summary>Where a face lies in its frame, as fractions of the frame's width and height from its top left.</summary>
public readonly record struct FaceBox(float Left, float Top, float Width, float Height);

/// <summary>
/// One face in one frame of a burst, read on the phone: whose it is (empty when the Rolodex doesn't know them), how open
/// the eyes are (0 to 1, negative when the detector couldn't say), how much it smiles, how far it is turned from the
/// camera, and how sharp the face is (<see cref="Sharpness"/>).
/// </summary>
public sealed record BurstFace(
    string ContactId, string Name, double EyesOpen, double Smiling, double TurnedDegrees, double Sharpness, FaceBox Box)
{
    public bool IsKnown => ContactId.Length > 0;
}

/// <summary>One frame of a burst: where it is in the burst, the faces in it, and how sharp the frame is as a whole.</summary>
public sealed record BurstFrame(int Index, IReadOnlyList<BurstFace> Faces, double Sharpness);

/// <summary>Whose best a frame is.</summary>
public sealed record BurstBest(string Name, int Frame);

/// <summary>
/// What Plate suggests for a burst: the frames it rings, the ones it crosses out, whose best each ringed frame is, and
/// whether one frame had everyone at their best.
/// </summary>
public sealed record BurstChoice(IReadOnlyList<int> Picked, IReadOnlyList<int> CrossedOut, IReadOnlyList<BurstBest> Best, bool OneFrame);

/// <summary>Holding Capture: how many have been taken, up to <see cref="Most"/>.</summary>
public readonly record struct BurstRun(int Count)
{
    /// <summary>The most one burst takes (the approved board 5).</summary>
    public const int Most = 30;

    public static readonly BurstRun Start = new(0);

    public bool MayTakeAnother => Count < Most;

    public BurstRun Taken() => MayTakeAnother ? new BurstRun(Count + 1) : this;
}

/// <summary>
/// Picking the best of a burst (the Plate card's approved boards 7 and 8). The frame where everyone the Rolodex knows is
/// at their best is ringed; when no one frame has everyone, the best frame for each person is. Whole frames only: a face
/// is never taken from one frame into another. A frame where someone blinks or the picture is blurred is crossed out.
/// With nobody known, every face counts and the best frame is ringed. It suggests; the owner keeps what they ring.
///
/// <para><b>Un-evidenced constants:</b> <see cref="Blinking"/>, <see cref="Blurred"/>, <see cref="Sharp"/> and
/// <see cref="Near"/> are reasoned, not measured. ML Kit's eyes-open probability is said to fall below a half on a
/// closed eye; the sharpness figures are a Laplacian's variance on a face scaled to <see cref="Sharpness.Side"/>, which
/// only a real burst on the phone can calibrate. Wrong, they fail visibly: frames crossed out that look fine, or a
/// blurred one ringed, and nothing is deleted until the owner keeps.</para>
/// </summary>
public static class BurstPick
{
    /// <summary>Eyes this open or less are blinking.</summary>
    public const double Blinking = 0.3;

    /// <summary>A face or frame this sharp or less is blurred.</summary>
    public const double Blurred = 40;

    /// <summary>A face this sharp scores fully for sharpness.</summary>
    public const double Sharp = 300;

    /// <summary>How close to their own best a person must be for a frame to count as their best too.</summary>
    public const double Near = 0.08;

    public static BurstChoice Choose(IReadOnlyList<BurstFrame> frames)
    {
        if (frames.Count == 0)
        {
            return new BurstChoice([], [], [], true);
        }

        var people = frames.SelectMany(frame => frame.Faces).Where(face => face.IsKnown)
            .Select(face => (face.ContactId, face.Name)).Distinct().ToList();
        bool Counts(BurstFace face) => people.Count == 0 || face.IsKnown;
        bool Crossed(BurstFrame frame) => frame.Sharpness <= Blurred || frame.Faces.Any(face => Counts(face) && Faulted(face));

        if (people.Count == 0)
        {
            double FrameScore(BurstFrame frame) => frame.Faces.Count > 0
                ? frame.Faces.Average(Score)
                : Math.Min(1, frame.Sharpness / Sharp);
            var clear = frames.Where(frame => !Crossed(frame)).ToList();
            var best = (clear.Count > 0 ? clear : frames)
                .OrderByDescending(FrameScore).ThenBy(frame => frame.Index).First().Index;
            return new BurstChoice([best], CrossedOut(frames, Crossed, [best]), [], true);
        }

        BurstFace? FaceOf(BurstFrame frame, string contact) => frame.Faces.FirstOrDefault(face => face.ContactId == contact);

        var bestScore = new Dictionary<string, double>();
        var bestFrame = new Dictionary<string, int>();
        foreach (var (contact, _) in people)
        {
            var present = frames.Select(frame => (frame, face: FaceOf(frame, contact))).Where(pair => pair.face is not null).ToList();
            var clear = present.Where(pair => !Faulted(pair.face!)).ToList();
            var top = (clear.Count > 0 ? clear : present)
                .OrderByDescending(pair => Score(pair.face!)).ThenBy(pair => pair.frame.Index).First();
            bestScore[contact] = Score(top.face!);
            bestFrame[contact] = top.frame.Index;
        }

        var everyone = frames
            .Where(frame => !Crossed(frame) && people.All(person =>
                FaceOf(frame, person.ContactId) is { } face && !Faulted(face) && Score(face) >= bestScore[person.ContactId] - Near))
            .OrderByDescending(frame => people.Sum(person => Score(FaceOf(frame, person.ContactId)!)))
            .ThenBy(frame => frame.Index)
            .FirstOrDefault();
        if (everyone is not null)
        {
            return new BurstChoice([everyone.Index], CrossedOut(frames, Crossed, [everyone.Index]),
                [.. people.Select(person => new BurstBest(person.Name, everyone.Index))], true);
        }

        var picked = bestFrame.Values.Distinct().Order().ToList();
        return new BurstChoice(picked, CrossedOut(frames, Crossed, picked),
            [.. people.Select(person => new BurstBest(person.Name, bestFrame[person.ContactId]))], false);
    }

    /// <summary>How good a face is, 0 to 1: eyes open, smiling, looking at you, sharp.</summary>
    public static double Score(BurstFace face)
    {
        var eyes = face.EyesOpen < 0 ? 0.5 : Math.Clamp(face.EyesOpen, 0, 1);
        var smile = face.Smiling < 0 ? 0.5 : Math.Clamp(face.Smiling, 0, 1);
        var facing = 1 - Math.Min(1, Math.Abs(face.TurnedDegrees) / 45);
        var sharp = Math.Min(1, face.Sharpness / Sharp);
        return (0.35 * eyes) + (0.2 * smile) + (0.2 * facing) + (0.25 * sharp);
    }

    private static bool Faulted(BurstFace face) =>
        (face.EyesOpen >= 0 && face.EyesOpen <= Blinking) || face.Sharpness <= Blurred;

    private static IReadOnlyList<int> CrossedOut(IReadOnlyList<BurstFrame> frames, Func<BurstFrame, bool> crossed, IReadOnlyList<int> picked) =>
        [.. frames.Where(frame => crossed(frame) && !picked.Contains(frame.Index)).Select(frame => frame.Index).Order()];
}

/// <summary>How sharp a patch of grey is: the variance of its Laplacian, the usual measure of focus. Zero on anything too small.</summary>
public static class Sharpness
{
    /// <summary>The side a face is scaled to before it is measured, so faces near and far are measured alike.</summary>
    public const int Side = 96;

    public static double Of(IReadOnlyList<byte> grey, int width, int height)
    {
        if (width < 3 || height < 3 || grey.Count < width * height)
        {
            return 0;
        }

        double sum = 0, squares = 0;
        var count = 0;
        for (var y = 1; y < height - 1; y++)
        {
            for (var x = 1; x < width - 1; x++)
            {
                var at = (y * width) + x;
                double laplacian = (4 * grey[at]) - grey[at - 1] - grey[at + 1] - grey[at - width] - grey[at + width];
                sum += laplacian;
                squares += laplacian * laplacian;
                count++;
            }
        }

        var mean = sum / count;
        return Math.Max(0, (squares / count) - (mean * mean));
    }
}
