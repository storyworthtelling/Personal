using Codex.Domain.Music;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Codex.Tests.Music
{
    /// <summary>
    /// A scan that never finished: the files that wouldn't read were asked for first on every run, and sixteen of them stopped
    /// it each time (owner, Jan 2027).
    /// </summary>
    public class FileTroubleTests
    {
        private static readonly DateTimeOffset Now = new(2027, 1, 2, 9, 0, 0, TimeSpan.Zero);
        private static readonly MusicFileVersion Version = new(100, 200);

        [Fact]
        public void AnUnreadableFileIsLetBeForADayThenAMonth()
        {
            var once = FileTrouble.Next(null, Version, Now);
            Assert.False(once.IsDue(Version, Now.AddHours(23)));
            Assert.True(once.IsDue(Version, Now.AddDays(1)));
            Assert.True(once.IsDue(new MusicFileVersion(101, 200), Now));

            var thrice = FileTrouble.Next(FileTrouble.Next(once, Version, Now), Version, Now);
            Assert.Equal(3, thrice.Tries);
            Assert.False(thrice.IsDue(Version, Now.AddDays(29)));
            Assert.True(thrice.IsDue(Version, Now.AddDays(30)));
            Assert.Equal(1, FileTrouble.Next(thrice, new MusicFileVersion(101, 200), Now).Tries);
        }

        [Fact]
        public void AFileLetBeIsNeitherReadNorForgotten()
        {
            var current = new Dictionary<string, MusicFileVersion> { ["bad"] = Version, ["new"] = Version };
            var plan = MusicScanPlan.Compute(current, new Dictionary<string, MusicFileVersion>(), letBe: new HashSet<string> { "bad" });

            Assert.Equal(["new"], plan.ToRead);
            Assert.Empty(plan.ToDelete);
        }

        [Theory]
        [InlineData(404, ScanFault.TheFiles)]
        [InlineData(403, ScanFault.Unclear)]
        [InlineData(401, ScanFault.Drives)]
        [InlineData(429, ScanFault.Drives)]
        [InlineData(503, ScanFault.Drives)]
        public void ARefusalIsReadFromItsStatus(int status, ScanFault fault) =>
            Assert.Equal(fault, FileTrouble.FaultOf(new InvalidOperationException("x"), status));

        [Fact]
        public void ALostConnectionIsNeverTheFiles()
        {
            Assert.Equal(ScanFault.Drives, FileTrouble.FaultOf(new HttpRequestException("x"), null));
            Assert.Equal(ScanFault.Drives, FileTrouble.FaultOf(new IOException("x"), null));
            Assert.Equal(ScanFault.Drives, FileTrouble.FaultOf(new TagLib.CorruptFileException("x", new IOException("y")), null));
            Assert.Equal(ScanFault.TheFiles, FileTrouble.FaultOf(new TagLib.CorruptFileException("x"), null));
            Assert.Equal(ScanFault.Unclear, FileTrouble.FaultOf(new EndOfStreamException("x"), null));
        }

        [Fact]
        public void AnyNumberOfBadFilesInARowNeverStopsTheScan()
        {
            var tally = new ScanFailureTally(total: 100);
            for (var file = 1; file <= 100; file++)
            {
                tally.Failed(file, 404, "DriveReadException", attempts: 2, filesOwn: true);
                if (file % 8 == 0)
                {
                    tally.EndBatch();
                }
            }

            Assert.False(tally.Tripped);
            Assert.Contains("100 of 100", tally.Summary());
        }

        [Fact]
        public void TheBookIsKeptInTheDatabase()
        {
            using var connection = new SqliteConnection("Data Source=:memory:");
            connection.Open();
            var book = new ScanBook(connection);
            book.SaveTrouble("bad", new FileTrouble(Version, 2, Now));
            book.OweLook("long");
            book.OweLook("longer");
            book.BeginLook("long");

            var again = new ScanBook(connection);
            Assert.Equal(new FileTrouble(Version, 2, Now), Assert.Single(again.Troubles()).Value);
            Assert.Equal([new LongLook("longer", 0), new LongLook("long", 1)], again.Looks());

            again.ForgetTrouble("bad");
            again.EndLook("long");
            Assert.Empty(again.Troubles());
            Assert.Equal("longer", Assert.Single(again.Looks()).FileId);
        }
    }
}

// The tag reader ships only with the head, and its exceptions are known by their namespace.
namespace TagLib
{
    internal sealed class CorruptFileException(string message, Exception? inner = null) : Exception(message, inner);
}
