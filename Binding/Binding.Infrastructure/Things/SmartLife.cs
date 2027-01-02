using System.Text.Json;
using Storyworthtelling.Things;
using Storyworthtelling.Voice.Secrets;

namespace Binding.Infrastructure.Things;

/// <summary>
/// The household's Smart Life keys. Tuya is asked for them only when somebody asks; they are kept on this phone, so the house works
/// with no network, and in the vault, so the other phone and a phone that was reset have them too. Called from any thread.
/// </summary>
public sealed class SmartLife
{
    private readonly string path;
    private readonly Func<SecretsVaultService> vault;
    private readonly HttpClient http;
    private readonly TimeProvider clock;
    private readonly Action<bool, string> log;
    private volatile BindingSecrets held;
    private long lastAsk = long.MinValue;

    private static readonly TimeSpan NotAgainFor = TimeSpan.FromMinutes(2);

    /// <param name="log">A line for the log, and whether it is a warning. Counts and outcomes only.</param>
    public SmartLife(string path, Func<SecretsVaultService> vault, HttpClient http, TimeProvider? clock = null, Action<bool, string>? log = null)
    {
        this.path = path;
        this.vault = vault;
        this.http = http;
        this.clock = clock ?? TimeProvider.System;
        this.log = log ?? ((_, _) => { });
        held = Load();
    }

    /// <summary>The project's codes, for the page's two fields. Empty until somebody has signed in on either phone.</summary>
    public (string AccessId, string AccessSecret) Codes => (held.TuyaAccessId, held.TuyaAccessSecret);

    public bool SignedIn => held.TuyaAskedAt > DateTimeOffset.MinValue;

    /// <summary>What became of the last ask since the app opened; null before one.</summary>
    public TuyaKeysOutcome? LastAsk { get; private set; }

    public IReadOnlyList<TuyaKey> Keys => held.TuyaThings.Select(Read).ToList();

    public TuyaKey? KeyFor(string id) => held.TuyaThings.FirstOrDefault(one => one.Id == id) is { } key ? Read(key) : null;

    /// <summary>
    /// A thing turned up that none of the keys open: a new one, or one set up again. The vault may have its key from the other
    /// phone; otherwise Tuya is asked, unless it has just been. True when there may be new keys.
    /// </summary>
    public async Task<bool> LookForKeysAsync(CancellationToken cancel)
    {
        if (await MeetVaultAsync(cancel))
        {
            return true;
        }

        var (id, secret) = Codes;
        var now = clock.GetTimestamp();
        var last = Interlocked.Read(ref lastAsk);
        if (id.Length == 0 || secret.Length == 0 || (last != long.MinValue && clock.GetElapsedTime(last, now) < NotAgainFor))
        {
            return false;
        }

        return await AskAsync(id, secret, cancel) is { Outcome: TuyaKeysOutcome.Got };
    }

    /// <summary>Asks Tuya for every thing's key. Only an answer with keys changes what is kept, so a failed ask loses nothing.</summary>
    public async Task<TuyaKeysAnswer> AskAsync(string accessId, string accessSecret, CancellationToken cancel)
    {
        Interlocked.Exchange(ref lastAsk, clock.GetTimestamp());
        var answer = await new TuyaCloud(http, accessId, accessSecret, clock).AskAsync(held.TuyaCenter, cancel);
        LastAsk = answer.Outcome;
        log(answer.Outcome != TuyaKeysOutcome.Got,
            $"SMART LIFE keys: {answer.Outcome}, {answer.Keys.Count} kept, {answer.LeftOut} left out{(answer.Code == 0 ? string.Empty : $" (code {answer.Code})")}");
        if (answer.Outcome != TuyaKeysOutcome.Got)
        {
            return answer;
        }

        var fresh = held with
        {
            TuyaAccessId = accessId,
            TuyaAccessSecret = accessSecret,
            TuyaCenter = answer.Center,
            TuyaAskedAt = clock.GetUtcNow(),
            TuyaThings = answer.Keys.Select(key => new TuyaThingSecret(key.Id, key.Key, key.Name, key.Kind.ToString())).ToList(),
        };
        Keep(fresh);
        await PublishAsync(cancel);
        return answer;
    }

    /// <summary>
    /// Takes the vault's copy when it is the later one, and sends this phone's when the vault's is older, which is what puts right
    /// a copy that couldn't be saved. True when this phone has new keys.
    /// </summary>
    public async Task<bool> MeetVaultAsync(CancellationToken cancel)
    {
        try
        {
            var loaded = await vault().LoadAsync(cancel);
            if (loaded.Status != SecretsVaultStatus.Loaded)
            {
                return false;
            }

            var kept = loaded.Vault.Binding;
            if (kept.TuyaAskedAt > held.TuyaAskedAt)
            {
                Keep(kept);
                log(false, $"SMART LIFE keys: {kept.TuyaThings.Count} from the vault");
                return true;
            }

            if (held.TuyaAskedAt > kept.TuyaAskedAt)
            {
                await PublishAsync(cancel);
            }
        }
        catch (Exception lost) when (lost is not OperationCanceledException)
        {
            // The vault says its own trouble in the log; the house works from this phone's copy.
        }

        return false;
    }

    private async Task PublishAsync(CancellationToken cancel)
    {
        var mine = held;
        await vault().PublishAsync(
            now => now.Binding.TuyaAskedAt > mine.TuyaAskedAt ? now : now with
            {
                Binding = now.Binding with
                {
                    TuyaAccessId = mine.TuyaAccessId,
                    TuyaAccessSecret = mine.TuyaAccessSecret,
                    TuyaCenter = mine.TuyaCenter,
                    TuyaAskedAt = mine.TuyaAskedAt,
                    TuyaThings = mine.TuyaThings,
                },
            },
            cancel);
    }

    private void Keep(BindingSecrets fresh)
    {
        var next = path + ".new";
        File.WriteAllText(next, JsonSerializer.Serialize(fresh));
        File.Move(next, path, overwrite: true);
        held = fresh;
    }

    // One that won't read is as good as none: the vault or Tuya has the keys.
    private BindingSecrets Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<BindingSecrets>(File.ReadAllText(path)) ?? new BindingSecrets() : new BindingSecrets();
        }
        catch (JsonException)
        {
            log(true, "SMART LIFE the kept keys couldn’t be read");
            return new BindingSecrets();
        }
    }

    private static TuyaKey Read(TuyaThingSecret one) =>
        new(one.Id, one.Key, one.Name, Enum.TryParse<ThingKind>(one.Kind, out var kind) ? kind : ThingKind.Plug);
}
