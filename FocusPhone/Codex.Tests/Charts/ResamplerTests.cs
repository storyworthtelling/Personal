using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class ResamplerTests
{
    private static float[] Tone(double frequency, int rate, double seconds) =>
        [.. Enumerable.Range(0, (int)(rate * seconds)).Select(i => (float)Math.Sin(2 * Math.PI * frequency * i / rate))];

    private static float[] Through(float[] sound, int from, int to, int piece)
    {
        var (made, resampler) = (new List<float>(), new Resampler(from, to));
        foreach (var chunk in sound.Chunk(piece))
        {
            resampler.Take(chunk, made.Add);
        }
        resampler.Finish(made.Add);
        return [.. made];
    }

    [Theory]
    [InlineData(44_100)]
    [InlineData(48_000)]
    [InlineData(22_050)]
    [InlineData(16_000)]
    public void AToneKeepsItsPitchAndStrength(int rate)
    {
        var made = Through(Tone(440, rate, 1), rate, 22_050, 1000);
        var wanted = Tone(440, 22_050, 1);

        Assert.InRange(made.Length, 22_049, 22_051);
        for (var i = 200; i < 21_800; i++)
        {
            Assert.Equal(wanted[i], made[i], 0.02);
        }
    }

    [Fact]
    public void WhatTheLowerRateCannotHoldIsLeftOut() =>
        Assert.True(Through(Tone(15_000, 44_100, 1), 44_100, 22_050, 4096).Skip(200).SkipLast(200).Max(Math.Abs) < 0.01);

    [Fact]
    public void HowItArrivesMakesNoDifference()
    {
        var tone = Tone(330, 48_000, 0.5);
        Assert.Equal(Through(tone, 48_000, 22_050, 7), Through(tone, 48_000, 22_050, 24_000));
    }
}
