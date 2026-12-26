using Watch.Domain.Beat;
using Watch.Domain.Updates;
using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// Where cadence tempo hears the beat from (P14 D4, W-7.1.6, PC3, A21, A85). While Beat has told Wave a beat lately, Beat's
/// beat leads, over Wave's own step counter, and whether or not Match your steps is on: a session the owner started is the
/// workout tempo is for. Once Beat goes quiet for <see cref="TempoLead.Fresh"/>, the step counter leads again if tempo is on,
/// else nothing does and the music goes back to as recorded. The beat is the receiver's last good one, on the watch's clock
/// since boot. And Wave says what it heard by a count that grows by tens, never a beat.
/// </summary>
public class TempoLeadTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void AFreshBeatFromBeatLeads()
    {
        var input = TempoLead.Choose(true, new HeldCue(168, S(100)), S(105), 150);

        Assert.Equal(new TempoInput(TempoFrom.Beat, 168), input);
    }

    [Fact]
    public void BeatLeadsWithMatchYourStepsOff()
    {
        Assert.Equal(new TempoInput(TempoFrom.Beat, 120), TempoLead.Choose(false, new HeldCue(120, S(100)), S(100), null));
    }

    [Fact]
    public void AStaleBeatGivesWayToTheStepCounter()
    {
        var cue = new HeldCue(168, S(100));

        Assert.Equal(TempoFrom.Beat, TempoLead.Choose(true, cue, S(100) + TempoLead.Fresh, 150).From);
        Assert.Equal(new TempoInput(TempoFrom.Steps, 150), TempoLead.Choose(true, cue, S(100) + TempoLead.Fresh + S(0.001), 150));
    }

    [Fact]
    public void AStaleBeatWithTempoOffIsNothing()
    {
        Assert.Equal(new TempoInput(TempoFrom.None, null), TempoLead.Choose(false, new HeldCue(168, S(1)), S(60), 150));
    }

    [Fact]
    public void WithNoBeatHeardTheStepsLeadWhileTempoIsOn()
    {
        Assert.Equal(new TempoInput(TempoFrom.Steps, 142), TempoLead.Choose(true, null, S(5), 142));
        Assert.Equal(new TempoInput(TempoFrom.Steps, null), TempoLead.Choose(true, null, S(5), null));
        Assert.Equal(new TempoInput(TempoFrom.None, null), TempoLead.Choose(false, null, S(5), 142));
    }

    [Fact]
    public void ABeatFromTheFutureIsNotFresh()
    {
        // The watch restarted since the beat was kept: the clock since boot went back.
        Assert.Equal(TempoFrom.Steps, TempoLead.Choose(true, new HeldCue(168, S(500)), S(20), 150).From);
    }

    [Fact]
    public void FreshIsTheDecidedWindow()
    {
        Assert.Equal(TimeSpan.FromSeconds(15), TempoLead.Fresh);
    }

    [Fact]
    public void ABeatFromBeatIsHeardByCadenceTempo()
    {
        // Beat's beat feeds the same CadenceTempo the step counter does: a run at 168 settles the tempo at 168.
        var tempo = new CadenceTempo();
        var t0 = new DateTimeOffset(2026, 12, 4, 7, 0, 0, TimeSpan.Zero);
        var playing = new TempoTrack("t0123456789abcdef", 120);

        TempoStep? moved = null;
        for (var second = 0; second <= 12; second++)
        {
            var input = TempoLead.Choose(false, new HeldCue(168, S(second)), S(second), null);
            if (tempo.Heard(input.Cadence, playing, [new TempoTrack("t1111111111111111", 166)], t0.AddSeconds(second)) is { Move: not TempoMove.Hold } step)
            {
                moved = step;
            }
        }

        Assert.Equal(168, tempo.Target);
        Assert.Equal(TempoMove.Crossfade, moved?.Move);
    }

    [Fact]
    public void WhatWaveHeardIsSaidByTens()
    {
        var tally = new CueTally();
        var said = new List<int>();
        for (var heard = 1; heard <= 120; heard++)
        {
            if (tally.Heard(ContractRefusal.None) is > 0 and var count)
            {
                said.Add(count);
            }
        }

        Assert.Equal([1, 10, 100], said);
    }

    [Fact]
    public void EachRefusalIsCountedApart()
    {
        var tally = new CueTally();

        Assert.Equal(1, tally.Heard(ContractRefusal.None));
        Assert.Equal(1, tally.Heard(ContractRefusal.Newer));
        Assert.Equal(1, tally.Heard(ContractRefusal.Unreadable));
        Assert.Equal(0, tally.Heard(ContractRefusal.Newer));
    }

    [Fact]
    public void WavesLinesAreTheContractAndTheOutcome()
    {
        Assert.Equal("CONTRACT beat/tempo: received v1", WaveLogLines.BeatTempo(TempoCue.Read(1, 168)));
        Assert.Equal("CONTRACT beat/tempo: received v1 10", WaveLogLines.BeatTempo(TempoCue.Read(1, 168), 10));
        Assert.Equal("CONTRACT beat/tempo: refused v2, newer than Wave reads", WaveLogLines.BeatTempo(TempoCue.Read(2, 168)));
        Assert.Equal("CONTRACT beat/tempo: refused, unreadable", WaveLogLines.BeatTempo(TempoCue.Read(1, 999)));
        Assert.Equal("TEMPO follows Beat", WaveLogLines.TempoFollows(TempoFrom.Beat));
        Assert.Equal("TEMPO follows Steps", WaveLogLines.TempoFollows(TempoFrom.Steps));
        Assert.Equal("TEMPO follows None", WaveLogLines.TempoFollows(TempoFrom.None));
    }

    [Fact]
    public void WavesLinesNeverCarryTheBeat()
    {
        Assert.DoesNotContain("168", WaveLogLines.BeatTempo(TempoCue.Read(1, 168)), StringComparison.Ordinal);
        Assert.DoesNotContain("168", WaveLogLines.BeatTempo(TempoCue.Read(2, 168)), StringComparison.Ordinal);
    }
}
