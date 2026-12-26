using Constitution.Domain.Groceries;
using Constitution.Domain.Household.Records;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Infrastructure.Meals;
using Storyworthtelling.Household;

namespace Constitution.Infrastructure.Household;

/// <summary>The staples over the household file, so both phones share one list (D184). Refused with the file's own sentence, and nothing written, while it will not open.</summary>
public sealed class HouseholdStaples(HouseholdFileService service) : IStapleBook
{
    public MealPantryRead Read() => new HouseholdMealPantry(service).Read();

    public string? Add(IReadOnlyList<string> names) => Edit((document, stamp, writer) => StapleRecords.Add(document, names, stamp, writer));

    public string? Need(IReadOnlyList<string> names, bool needed) =>
        Edit((document, stamp, writer) => StapleRecords.Need(document, names, needed, stamp, writer));

    public string? Move(string name, Aisle aisle) => Edit((document, stamp, writer) => StapleRecords.Move(document, name, aisle, stamp, writer));

    public string? Remove(string name) => Edit((document, stamp, writer) => StapleRecords.Remove(document, name, stamp, writer));

    public string? PutBack(Staple staple) => Edit((document, stamp, writer) => StapleRecords.PutBack(document, staple, stamp, writer));

    public string? Rename(string name, string to)
    {
        if (string.IsNullOrWhiteSpace(to) || to.Trim().Length > Staple.MaxNameLength)
        {
            return StapleWords.NeedsAName;
        }

        var taken = false;
        var refused = Edit((document, stamp, writer) =>
        {
            taken = IngredientNames.Key(name) != IngredientNames.Key(to) && StapleRecords.IsKept(document, to);
            return taken ? document : StapleRecords.Rename(document, name, to, stamp, writer);
        });
        return refused ?? (taken ? StapleWords.AlreadyKept : null);
    }

    private string? Edit(Func<HouseholdDocument, HlcTimestamp, string, HouseholdDocument> edit)
    {
        if (service.BlockedSentence is { } blocked)
        {
            return blocked;
        }

        try
        {
            service.EditAsync(edit, CancellationToken.None).GetAwaiter().GetResult();
            return null;
        }
        catch (HouseholdUnreadableException exception)
        {
            return exception.Message;
        }
        catch (HouseholdFormatException)
        {
            return HouseholdSentences.LocalDamaged;
        }
    }
}
