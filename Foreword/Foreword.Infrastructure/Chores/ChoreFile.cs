using System.Globalization;
using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Storyworthtelling.Household;
using Storyworthtelling.People;

namespace Foreword.Infrastructure.Chores;

/// <summary>Where the chore file stands on this phone.</summary>
public enum ChoreFileState
{
    NotCompared,

    /// <summary>No passphrase or no Google account here: the phone's copy is all there is.</summary>
    LocalOnly,

    /// <summary>No file is visible to this account, and only the owner's phone creates it.</summary>
    WaitingForShare,

    Synced,

    /// <summary>Drive couldn't be reached; the next pass tries again.</summary>
    Offline,

    /// <summary>The file won't open here (passphrase, damage, a newer build). It is left exactly as it is and edits wait.</summary>
    Unreadable,
}

public sealed record ChoreStanding(ChoreFileState State, DateTimeOffset? LastSynced, string Sentence, HouseholdUnreadableReason? Reason = null)
{
    public static ChoreStanding NotCompared { get; } = new(ChoreFileState.NotCompared, null, string.Empty);
}

/// <summary>What the head tells the file about this phone, read live. The passphrase is only ever asked whether it is there.</summary>
public sealed record ChoreFileSeams(Func<bool> HasPassphrase, Func<bool> HasAccount, Func<DateTimeOffset> Now);

/// <summary>Everything the shared section holds, as this phone's copy last read it.</summary>
public sealed record ChoreBook(IReadOnlyList<SharedChore> Chores, ChoreCaps Caps, DateTimeOffset? OwnerLastHeard = null)
{
    /// <summary>Who is away and when, as each phone last said of its own person.</summary>
    public HouseholdAway Away { get; init; } = HouseholdAway.None;
}

/// <summary>
/// The household's chores, kept in one encrypted merge-safe Drive file that <b>both</b> phones read
/// and write: the phone's own copy is the working copy every screen reads and every edit lands in, and
/// Drive is reached only by <see cref="SyncAsync"/>, so a phone without a network keeps working and
/// loses nothing. Each chore is one record, so two phones changing different chores never disturb each
/// other; only the owner's account creates the file, and the partner's phone joins it once shared.
///
/// <para><b>Never over a file that cannot be opened (G14):</b> the Drive store refuses before any
/// write, and a file that will not open puts this phone in <see cref="ChoreFileState.Unreadable"/>,
/// where every edit is refused with the reason.</para>
/// </summary>
public sealed class ChoreFile
{
    /// <summary>The Drive file's name. The address, not a description, so it is frozen.</summary>
    public const string FileName = "storyworthtelling-foreword-chores.json";

    private readonly IHouseholdStore local;
    private readonly DriveHouseholdStore shared;
    private readonly PeopleInstallStore install;
    private readonly ChoreFileSeams seams;
    private readonly SemaphoreSlim editGate = new(1, 1);
    private readonly SemaphoreSlim passGate = new(1, 1);
    private ChoreStanding standing = ChoreStanding.NotCompared;

    public ChoreFile(IHouseholdStore local, DriveHouseholdStore shared, PeopleInstallStore install, ChoreFileSeams seams)
    {
        this.local = local ?? throw new ArgumentNullException(nameof(local));
        this.shared = shared ?? throw new ArgumentNullException(nameof(shared));
        this.install = install ?? throw new ArgumentNullException(nameof(install));
        this.seams = seams ?? throw new ArgumentNullException(nameof(seams));
    }

    /// <summary>Raised after an edit lands, so a pass is wanted once a quiet moment has passed.</summary>
    public event Action? SyncWanted;

    public ChoreStanding Standing => Volatile.Read(ref standing);

    /// <summary>The phone's copy. A damaged copy throws <see cref="HouseholdFormatException"/> and is left as it is.</summary>
    public async Task<ChoreBook> ReadAsync(CancellationToken cancellationToken)
    {
        var document = await local.LoadAsync(cancellationToken);
        return new ChoreBook(
            [
                .. document.LiveRecords
                    .Where(record => record.Key.Kind == ChoreRecords.ChoreKind)
                    .Select(ChoreRecords.ReadChore)
                    .OfType<SharedChore>()
                    .OrderBy(chore => chore.Task.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(chore => chore.Id, StringComparer.Ordinal),
            ],
            ChoreRecords.ReadCaps(document),
            ChoreRecords.ReadBeat(document))
        {
            Away = ChoreRecords.ReadAway(document),
        };
    }

    /// <summary>Saves a whole chore. Only the fields it holds change; any a newer build added are kept.</summary>
    public Task SaveAsync(SharedChore chore, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chore);
        var key = ChoreRecords.KeyOf(chore.Id);
        var fields = ChoreRecords.FieldsOf(chore);
        return EditAsync(
            (document, stamp, writer) => document.With(
                document.Live(key) is { } existing
                    ? existing.Edit(fields, ChoreRecords.SchemaVersion, stamp(), writer)
                    : HouseholdRecord.Write(key, ChoreRecords.SchemaVersion, fields, stamp(), writer)),
            cancellationToken);
    }

    /// <summary>Ticks a chore off for a day. This is what the handwriting read-back calls when it sees a tick.</summary>
    public async Task CompleteAsync(string choreId, DateOnly date, CancellationToken cancellationToken) =>
        await SaveAsync(SharedChores.Complete(await FindAsync(choreId, cancellationToken), date), cancellationToken);

    /// <summary>Sends a chore to another person: declining and being given one are the same move.</summary>
    public async Task ReassignAsync(string choreId, string personId, CancellationToken cancellationToken) =>
        await SaveAsync(SharedChores.Assign(await FindAsync(choreId, cancellationToken), personId), cancellationToken);

    private async Task<SharedChore> FindAsync(string choreId, CancellationToken cancellationToken) =>
        (await ReadAsync(cancellationToken)).Chores.FirstOrDefault(chore => string.Equals(chore.Id, choreId, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException($"There is no chore '{choreId}' on this phone.");

    public Task DeleteAsync(string choreId, CancellationToken cancellationToken)
    {
        var key = ChoreRecords.KeyOf(choreId);
        return EditAsync(
            (document, stamp, writer) => document.Live(key) is { } existing ? document.With(existing.Delete(stamp(), writer)) : document,
            cancellationToken);
    }

    /// <summary>
    /// The owner's install says it is alive. The partner's reads it to know whether to plan in the owner's place,
    /// so only the owner's install writes it.
    /// </summary>
    public Task RecordOwnerBeatAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        var key = ChoreRecords.OwnerBeatKey;
        var fields = ChoreRecords.BeatFields(at);
        return EditAsync(
            (document, stamp, writer) => document.With(
                document.Live(key) is { } existing
                    ? existing.Edit(fields, ChoreRecords.SchemaVersion, stamp(), writer)
                    : HouseholdRecord.Write(key, ChoreRecords.SchemaVersion, fields, stamp(), writer)),
            cancellationToken);
    }

    /// <summary>
    /// This phone's person's days away. Written only by their own phone, and only when it changes, so opening a screen
    /// is not an edit. Says whether it wrote.
    /// </summary>
    public async Task<bool> SetAwayAsync(string personId, IReadOnlyList<AwayDays> days, CancellationToken cancellationToken)
    {
        if ((await ReadAsync(cancellationToken)).Away.DaysOf(personId).SequenceEqual(days))
        {
            return false;
        }

        var key = ChoreRecords.AwayKeyOf(personId);
        var fields = ChoreRecords.AwayFields(days);
        await EditAsync(
            (document, stamp, writer) => document.With(
                document.Live(key) is { } existing
                    ? existing.Edit(fields, ChoreRecords.SchemaVersion, stamp(), writer)
                    : HouseholdRecord.Write(key, ChoreRecords.SchemaVersion, fields, stamp(), writer)),
            cancellationToken);
        return true;
    }

    public Task SetCapAsync(string personId, DayOfWeek day, int minutes, CancellationToken cancellationToken)
    {
        var key = ChoreRecords.CapsKeyOf(personId);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ChoreRecords.CapField(day)] = ChoreCaps.None.With(personId, day, minutes).MinutesFor(personId, day).ToString(CultureInfo.InvariantCulture),
        };
        return EditAsync(
            (document, stamp, writer) => document.With(
                document.Live(key) is { } existing
                    ? existing.Edit(fields, ChoreRecords.SchemaVersion, stamp(), writer)
                    : HouseholdRecord.Write(key, ChoreRecords.SchemaVersion, fields, stamp(), writer)),
            cancellationToken);
    }

    private async Task EditAsync(Func<HouseholdDocument, Func<HlcTimestamp>, string, HouseholdDocument> edit, CancellationToken cancellationToken)
    {
        if (Standing is { State: ChoreFileState.Unreadable, Reason: { } reason } blocked)
        {
            throw new HouseholdUnreadableException(reason, blocked.Sentence);
        }

        await editGate.WaitAsync(cancellationToken);
        try
        {
            var document = await local.LoadAsync(cancellationToken);
            var (id, last) = install.Load();
            var clock = new HybridLogicalClock(last);
            clock.Witness(document.MaxStamp, seams.Now().ToUnixTimeMilliseconds());
            var changed = edit(document, () => clock.Now(seams.Now().ToUnixTimeMilliseconds()), id);
            if (changed.ContentEquals(document))
            {
                return;
            }

            await local.SaveAsync(changed, cancellationToken);
            install.SaveClock(clock.Last);
        }
        finally
        {
            editGate.Release();
        }

        SyncWanted?.Invoke();
    }

    /// <summary>One pass against Drive. Never throws for the file's sake: every ending is a standing with a fixed sentence.</summary>
    public async Task<ChoreStanding> SyncAsync(CancellationToken cancellationToken)
    {
        await passGate.WaitAsync(cancellationToken);
        try
        {
            var settled = await PassAsync(cancellationToken);
            Volatile.Write(ref standing, settled);
            return settled;
        }
        finally
        {
            passGate.Release();
        }
    }

    private async Task<ChoreStanding> PassAsync(CancellationToken cancellationToken)
    {
        var last = Standing.LastSynced;
        if (!seams.HasPassphrase())
        {
            return new ChoreStanding(ChoreFileState.LocalOnly, last, "The chores are on this phone only until the vault passphrase is entered.");
        }

        if (!seams.HasAccount())
        {
            return new ChoreStanding(ChoreFileState.LocalOnly, last, "The chores are on this phone only until you sign in to Google.");
        }

        try
        {
            var mine = await local.LoadAsync(cancellationToken);
            var result = await shared.PublishAsync(mine, cancellationToken);
            await AdoptAsync(result.Held, cancellationToken);
            return result.Outcome switch
            {
                HouseholdPublishOutcome.NotYetShared => Waiting(last),
                HouseholdPublishOutcome.AlreadyCurrent or HouseholdPublishOutcome.Written when result.Held.Records.Count == 0 => Waiting(last),
                HouseholdPublishOutcome.AlreadyCurrent or HouseholdPublishOutcome.Written => new ChoreStanding(ChoreFileState.Synced, seams.Now(), string.Empty),
                _ => new ChoreStanding(ChoreFileState.Offline, last, "The chores will be compared again soon."),
            };
        }
        catch (HouseholdUnreadableException exception)
        {
            return new ChoreStanding(
                ChoreFileState.Unreadable, last,
                "The chore file in Drive won’t open on this phone, so it’s left exactly as it is. Check the vault passphrase.",
                exception.Reason);
        }
        catch (HouseholdFormatException)
        {
            return new ChoreStanding(
                ChoreFileState.Unreadable, last,
                "This phone’s copy of the chores won’t open, so it’s left exactly as it is.",
                HouseholdUnreadableReason.Damaged);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Drive unreachable, a refused token, a timeout: the transport's types cannot be listed; the next pass tries again.
            return new ChoreStanding(ChoreFileState.Offline, last, "The chores will be compared again soon.");
        }
    }

    private static ChoreStanding Waiting(DateTimeOffset? last) =>
        new(ChoreFileState.WaitingForShare, last, "The chores appear here once the owner shares '" + FileName + "' from their Drive.");

    // What the pass settled on, merged into the phone's copy as it stands now, so an edit made while the pass was on the network is kept.
    private async Task AdoptAsync(HouseholdDocument published, CancellationToken cancellationToken)
    {
        await editGate.WaitAsync(cancellationToken);
        try
        {
            var now = await local.LoadAsync(cancellationToken);
            var kept = HouseholdSync.Adopt(now, published);
            if (!kept.ContentEquals(now))
            {
                await local.SaveAsync(kept, cancellationToken);
            }
        }
        finally
        {
            editGate.Release();
        }
    }
}
