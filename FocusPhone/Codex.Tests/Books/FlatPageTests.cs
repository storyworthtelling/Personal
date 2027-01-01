using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class FlatPageTests
{
    private const int Width = 1000;
    private const int Height = 1500;
    private const int Left = 150;
    private const int Right = 850;
    private const int First = 150;
    private const int Step = 34;
    private const int Lines = 36;

    // Rows of letters, each a few dots of ink, bent and leaning however a test says, with a paragraph's last line short.
    private static GreyPhoto Page(Func<double, double, double> lift, Func<double, double>? lean = null, Action<Action<int, int>>? beside = null)
    {
        var dots = Enumerable.Repeat((byte)255, Width * Height).ToArray();
        void Ink(int x, int y)
        {
            if (x is >= 0 and < Width && y is >= 0 and < Height)
            {
                dots[y * Width + x] = 0;
            }
        }
        var random = new Random(7);
        for (var line = 0; line < Lines; line++)
        {
            var foot = First + line * Step;
            var end = line % 6 == 5 ? (Left + Right) / 2 : Right;
            for (var x = line % 6 == 0 ? Left + 30 : Left; x < end - 6; x += random.Next(5) == 0 ? 18 : 10)
            {
                var tall = random.Next(3) == 0 ? 15 : 10;
                for (var up = 0; up < tall; up++)
                {
                    for (var over = 0; over < 3; over++)
                    {
                        var at = x + over + (lean?.Invoke(foot) ?? 0);
                        Ink((int)at, (int)Math.Round(foot - up + lift(at, foot)));
                        Ink((int)at + 4, (int)Math.Round(foot - up / 2 + lift(at, foot)));
                    }
                }
            }
        }
        beside?.Invoke(Ink);
        return new GreyPhoto(dots, Width, Height);
    }

    // How far the lowest ink near a line's foot wanders from one end of the line to the other.
    private static double Wander(GreyPhoto page, int line)
    {
        var foot = First + line * Step;
        var feet = new List<int>();
        for (var from = Left + 40; from + 40 < Right; from += 40)
        {
            var low = Enumerable.Range(foot - 16, 33).Where(y => Enumerable.Range(from, 40).Any(x => page[x, y] < 128)).DefaultIfEmpty(foot).Max();
            feet.Add(low);
        }
        return feet.Max() - feet.Min();
    }

    private static int FirstInk(GreyPhoto page, int line)
    {
        var foot = First + line * Step;
        return Enumerable.Range(0, Width).First(x => Enumerable.Range(foot - 12, 12).Any(y => page[x, y] < 128));
    }

    // Steep by the spine and nearly flat at the other edge, and the other way at the foot, as a page held open is.
    private static double Held(double x, double y) => 70 * Math.Pow(Math.Max(0, x - 400) / 450, 2) * (1 - 1.6 * y / Height);

    [Fact]
    public void LinesThatBendTowardTheSpineComeOutStraight()
    {
        var bent = Page(Held);
        var flat = FlatPage.Of(bent).Flat(bent);

        Assert.True(Wander(bent, 1) > 12);
        foreach (var line in new[] { 1, 8, 15, 22, 28, 34 })
        {
            Assert.InRange(Wander(flat, line), 0, 4);
        }
    }

    [Fact]
    public void APageThatLiesFlatIsLeftAlone()
    {
        var page = Page((_, _) => 0);
        var flat = FlatPage.Of(page);

        var from = flat.Source(700, 300)!.Value;

        Assert.InRange(from.X, 696, 704);
        Assert.InRange(from.Y, 297, 303);
    }

    [Fact]
    public void AMarginThatLeansIsStoodUp()
    {
        var leaning = Page((_, _) => 0, y => (y - 750) * 0.06);
        var flat = FlatPage.Of(leaning).Flat(leaning);

        Assert.True(Math.Abs(FirstInk(leaning, 1) - FirstInk(leaning, 34)) > 50);
        Assert.InRange(Math.Abs(FirstInk(flat, 1) - FirstInk(flat, 34)), 0, 6);
    }

    [Fact]
    public void WhatShowsOfTheFacingPageIsCutOff()
    {
        var page = Page((_, _) => 0, beside: ink =>
        {
            for (var y = 60; y < 1480; y++)
            {
                for (var x = 930; x < Width; x++)
                {
                    if (y % 30 < 12 && x % 9 < 4)
                    {
                        ink(x, y);
                    }
                }
            }
        });

        var flat = FlatPage.Of(page).Flat(page);

        Assert.DoesNotContain(Enumerable.Range(100, 1200), y => Enumerable.Range(930, 69).Any(x => flat[x, y] < 128));
        Assert.Contains(Enumerable.Range(Right - 40, 40), x => Enumerable.Range(First + Step - 12, 12).Any(y => flat[x, y] < 128));
    }

    [Fact]
    public void AColumnOfReferencesWithWhiteOutsideItStays()
    {
        var page = Page((_, _) => 0, beside: ink =>
        {
            for (var y = 140; y < 1300; y++)
            {
                for (var x = 900; x < 960; x++)
                {
                    if (y % 20 < 9 && x % 7 < 3)
                    {
                        ink(x, y);
                    }
                }
            }
        });

        var flat = FlatPage.Of(page).Flat(page);

        Assert.Contains(Enumerable.Range(600, 100), y => Enumerable.Range(890, 80).Any(x => flat[x, y] < 128));
    }

    [Fact]
    public void ABlankPageOrACoverHasNothingToGoBy() =>
        Assert.False(FlatPage.Of(new GreyPhoto(Enumerable.Repeat((byte)200, Width * Height).ToArray(), Width, Height)).Changes);
}
