using System.Text.Json;
using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;

namespace Score;

/// <summary>
/// The on-device home of the week's crate — the raw title + track ids the Friday
/// worker chose, when it was generated, and what has been struck out of it. Ids are
/// re-resolved against the live catalog at display time (via PlaylistPlan), so a
/// changed library never leaves a stale record in the crate.
///
/// There is no "dismissed" flag any more. The shelf it belonged to was something you
/// got rid of; a crate is something you go to.
/// </summary>
public class FridayPicksStore
{
    private const string PreferencesName = "fridayPicks";
    private const string SelectionKey = "selection";
    private const string GeneratedKey = "generatedUtc";
    private const string VetoedKey = "vetoed";
    private const string HistoryKey = "history";
    private const string HeldKey = "held";
    private const string AnsweredKey = "answeredUtc";

    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly ISharedPreferences preferences;

    public FridayPicksStore(Context context) =>
        preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    public DateTimeOffset? GeneratedUtc
    {
        get
        {
            var ticks = preferences.GetLong(GeneratedKey, 0);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    /// <summary>
    /// When the week was last settled: a crate saved, or an answer with nothing new in it, which leaves the old crate up. A
    /// week that was answered isn't owed (<see cref="FridayPicksSchedule"/>), or an empty one would be asked for every day.
    /// </summary>
    public DateTimeOffset? AnsweredUtc
    {
        get
        {
            var ticks = Math.Max(preferences.GetLong(AnsweredKey, 0), preferences.GetLong(GeneratedKey, 0));
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
        set => preferences.Edit()!.PutLong(AnsweredKey, value?.UtcTicks ?? 0)!.Apply();
    }

    /// <summary>
    /// The ids struck out of this week's crate. Held here rather than in the crate
    /// because a strike has to survive leaving the tab — a veto undone by walking
    /// away from it is not a veto — and because the week's strikes are what gets
    /// folded into the taste profile when the stack is replaced.
    /// </summary>
    public IReadOnlyList<string> Vetoed
    {
        get => ReadIds(VetoedKey);
        set => preferences.Edit()!.PutString(VetoedKey, JsonSerializer.Serialize(value, SerializerOptions))!.Apply();
    }

    /// <summary>
    /// The ids the owner kept for next week with Later (owner's ruling, Dec 2026). Friday lays them on top of the new
    /// pile (<see cref="PileCarry"/>) and then forgets them, so a pick kept again is kept again by hand.
    /// </summary>
    public IReadOnlyList<string> Held
    {
        get => ReadIds(HeldKey);
        set => preferences.Edit()!.PutString(HeldKey, JsonSerializer.Serialize(value, SerializerOptions))!.Apply();
    }

    /// <summary>
    /// What the last weeks' crates offered (<see cref="CrateHistory"/>). Unlike the strikes it
    /// outlives the crate it came from: it is what keeps next Friday from naming the same
    /// records again.
    /// </summary>
    public CrateHistory History
    {
        get => CrateHistoryCodec.Read(preferences.GetString(HistoryKey, null));
        set => preferences.Edit()!.PutString(HistoryKey, CrateHistoryCodec.Write(value))!.Apply();
    }

    /// <summary>
    /// The week's picks. Records the owner does not have, so they are held by name
    /// rather than by a library id — there is no id for something not in the library,
    /// which is what the old shape got wrong.
    /// </summary>
    public IReadOnlyList<Recommendation> LoadPicks()
    {
        var json = preferences.GetString(SelectionKey, null);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            // A crate written by the previous shape was a title plus library ids. It
            // cannot be converted into records the owner does not own, so it reads as
            // empty and Friday fills it properly.
            return JsonSerializer.Deserialize<List<Recommendation>>(json, SerializerOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Replaces the week's pile. The strikes and the Laters go with the pile they belonged to: what Later kept is
    /// carried by the caller (<see cref="PileCarry.Next"/>) before this, and a decision held over from a pile that is
    /// gone must not colour the new one.
    /// </summary>
    public void Save(IReadOnlyList<Recommendation> picks, DateTimeOffset generatedUtc) =>
        preferences.Edit()!
            .PutString(SelectionKey, JsonSerializer.Serialize(picks, SerializerOptions))!
            .PutLong(GeneratedKey, generatedUtc.UtcTicks)!
            .PutString(VetoedKey, JsonSerializer.Serialize(Array.Empty<string>(), SerializerOptions))!
            .PutString(HeldKey, JsonSerializer.Serialize(Array.Empty<string>(), SerializerOptions))!
            .Apply();

    private IReadOnlyList<string> ReadIds(string key)
    {
        var json = preferences.GetString(key, null);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, SerializerOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
