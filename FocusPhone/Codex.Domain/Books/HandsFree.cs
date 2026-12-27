namespace Codex.Domain.Books;

public enum HandsFreeStep
{
    /// <summary>No book in the picture, or one that was just taken and hasn't been turned.</summary>
    Waiting,

    /// <summary>Something is moving: a hand, or a page turning.</summary>
    Moving,

    /// <summary>The book has just come to rest.</summary>
    Settling,

    /// <summary>It has lain still long enough: take it now.</summary>
    Take,
}

/// <summary>
/// Decides when to take a spread with nobody touching the phone. A spread is taken once it has lain still, and the next
/// only after something big has moved, since a still book looks the same whether or not it has been taken.
/// </summary>
public sealed class HandsFree
{
    /// <summary>How long a book lies still before it is taken. Reasoned, not measured.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(700);

    private const int LongSide = 80;
    private const int Changed = 14;
    private const double Moving = 0.02;
    private const double Turning = 0.12;

    private GreyPhoto? last;
    private TimeSpan? stillSince;
    private bool turned = true;

    /// <param name="found">Whether there are pages in the frame.</param>
    public HandsFreeStep Look(GreyPhoto frame, bool found, TimeSpan at)
    {
        var small = frame.Shrunk(Math.Max(1, Math.Max(frame.Width, frame.Height) / LongSide));
        var share = last is { } before && before.Width == small.Width && before.Height == small.Height ? Share(before, small) : 1;
        last = small;
        turned |= share >= Turning;
        if (share >= Moving)
        {
            stillSince = null;
            return HandsFreeStep.Moving;
        }

        stillSince ??= at;
        if (!found || !turned)
        {
            return HandsFreeStep.Waiting;
        }
        if (at - stillSince < Rest)
        {
            return HandsFreeStep.Settling;
        }
        turned = false;
        return HandsFreeStep.Take;
    }

    /// <summary>The last one didn't come out, so the same spread is wanted again.</summary>
    public void Again() => turned = true;

    // The share of the frame that changed, whatever the light did meanwhile.
    private static double Share(GreyPhoto before, GreyPhoto now)
    {
        var lighter = now.Dots.Average(dot => (double)dot) - before.Dots.Average(dot => (double)dot);
        var changed = 0;
        for (var i = 0; i < now.Dots.Length; i++)
        {
            if (Math.Abs(now.Dots[i] - before.Dots[i] - lighter) > Changed)
            {
                changed++;
            }
        }
        return changed / (double)now.Dots.Length;
    }
}
