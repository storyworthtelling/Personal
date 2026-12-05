using Xunit;
using System.Text;
using Codex.Infrastructure.Wave;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Codex.Tests.Wave;

/// <summary>
/// Score's end of the wrist's log relay (P14 C4, the owner's request): a batch of Wave's lines read on
/// <see cref="WatchIdentity.WaveLogPath"/>, refused whole when newer or malformed, capped, and checked again here for anything
/// shaped like an address, a Drive id or a token, which is dropped and counted. What is kept goes to Score's own log under the
/// source "Wave", and rides Score's outbox to the weekly loop.
/// </summary>
public class WristLogIntakeTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void PlainLinesAreKept()
    {
        var taken = WristLogIntake.Take(Encode(2, "KEYS route Watch: None (seen 1)", "WAVE the player stopped on an error"));

        Assert.Equal(ContractRefusal.None, taken.Refusal);
        Assert.Equal(["KEYS route Watch: None (seen 1)", "WAVE the player stopped on an error"], taken.Lines.Select(line => line.Text));
        Assert.Equal(2, taken.DroppedOnWrist);
        Assert.Equal(0, taken.Refused);
    }

    [Fact]
    public void ANewerBatchIsRefused()
    {
        var taken = WristLogIntake.Take(Encoding.UTF8.GetBytes("""{"v":9,"kind":"lines"}"""));

        Assert.Equal(ContractRefusal.Newer, taken.Refusal);
        Assert.Empty(taken.Lines);
    }

    [Fact]
    public void AMalformedBatchIsRefused()
    {
        var taken = WristLogIntake.Take(Encoding.UTF8.GetBytes("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"info","at":1}]}"""));

        Assert.Equal(ContractRefusal.Unreadable, taken.Refusal);
        Assert.Empty(taken.Lines);
    }

    [Theory]
    [InlineData("WAVE fetching https://www.example.com/the-long-field/episode-42.mp3 stopped")]
    [InlineData("WAVE header Bearer invented-token-for-the-tests")]
    [InlineData("WAVE token ya29.invented-token-for-the-tests")]
    [InlineData("WAVE the host was www.example.com")]
    [InlineData("WAVE fetching from media.example.com stopped")]
    [InlineData("WAVE example.org refused the stream")]
    [InlineData("WAVE cdn.example.net:443 timed out")]
    [InlineData("WAVE the feed at feeds.invented.example would not open")]
    [InlineData("WAVE it stopped at example.com.")]
    public void ALineCarryingAPayloadIsDroppedAndCounted(string text)
    {
        var taken = WristLogIntake.Take(Encode(0, "KEYS route Phone: None (seen 1)", text));

        Assert.Equal(["KEYS route Phone: None (seen 1)"], taken.Lines.Select(line => line.Text));
        Assert.Equal(1, taken.Refused);
    }

    [Fact]
    public void ALineCarryingADriveIdIsDroppedAndCounted()
    {
        // An invented Drive-id shape, assembled at run time so the repository's key scan doesn't read it as a key.
        var text = "WAVE a file " + string.Concat(Enumerable.Repeat("aB3dE", 7)) + " would not open";

        var taken = WristLogIntake.Take(Encode(0, "KEYS route Phone: None (seen 1)", text));

        Assert.Equal(["KEYS route Phone: None (seen 1)"], taken.Lines.Select(line => line.Text));
        Assert.Equal(1, taken.Refused);
    }

    [Theory]
    [InlineData("KEYS route Watch: ConsentOnWatch (seen 10)")]
    [InlineData("WAVE stopped: System.InvalidOperationException < System.IO.IOException |   at Wave.Wear.WavePlayerService.Failed(PlaybackException error)")]
    [InlineData("WAVE an item t4fdb749d751c0767 is named by its digest")]
    [InlineData("WAVE queue asked: Answered 3")]
    [InlineData("WAVE stopped: Java.IO.IOException < java.io.IOException | at androidx.media3.exoplayer.ExoPlayerImplInternal.handleMessage")]
    [InlineData("WAVE stopped: Java.Lang.IllegalStateException | at android.app.ContextImpl.startServiceCommon")]
    [InlineData("WAVE the player stopped on an error. It goes on next time.")]
    public void PlainLinesAreNotTakenForPayloads(string text)
    {
        Assert.False(WristLogIntake.CarriesPayload(text));
    }

    [Fact]
    public void TheLinesAreCapped()
    {
        Assert.Equal(WristLogLimits.BatchLines, WristLogIntake.MostLines);
    }

    [Fact]
    public void TheLevelsArrive()
    {
        var batch = new WristLogBatch("w-1", 0, [new WristLine(WristLevel.Warn, At, "WAVE a")]);

        Assert.Equal(WristLevel.Warn, WristLogIntake.Take(WristLogCodec.Encode(batch)).Lines.Single().Level);
    }

    [Fact]
    public void ARelayedLineIsMarkedAsTheWrists()
    {
        var line = new WristLine(WristLevel.Info, At, "KEYS route Watch: None (seen 1)");

        Assert.Equal("WRIST 2026-12-04T09:30:00.000+00:00 KEYS route Watch: None (seen 1)", WristLogIntake.Line(line));
    }

    [Fact]
    public void ARefusedBatchSaysWhy()
    {
        Assert.Equal("WAVE log lines from the wrist refused: Newer", WristLogIntake.Refused(ContractRefusal.Newer));
    }

    [Fact]
    public void WhatWasLostIsCounted()
    {
        Assert.Equal("WAVE log lines from the wrist: 4 dropped on the wrist, 2 refused here", WristLogIntake.Lost(4, 2));
    }

    private static byte[] Encode(int dropped, params string[] texts) =>
        WristLogCodec.Encode(new WristLogBatch("w-0123456789abcdef", dropped, texts.Select(text => new WristLine(WristLevel.Info, At, text)).ToList()));
}
