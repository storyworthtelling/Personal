using System.Text.Json;

namespace Foreword.Domain.Tasks;

/// <summary>Asking which tasks need somebody at home, all in one question, and reading the answer.</summary>
public static class HomeNeeds
{
    /// <summary>The most asked about at once; the rest wait for the next look.</summary>
    public const int Most = 80;

    // not copy: the model's instruction
    public const string Instruction =
        "You are given a numbered list of chores and habits from a household planner. For each one say whether it can only be " +
        "done at home. Watering plants, taking bins out, cleaning, laundry, feeding a pet and anything done to the house, " +
        "yard or car at home are true. Reading, exercise, vitamins, phone calls, messages, paying a bill and anything a " +
        "person can do from a hotel are false. Reply with only JSON of the form {\"1\": true, \"2\": false}, using the numbers " +
        "given. Leave a number out when you cannot tell.";

    public static string Ask(IReadOnlyList<string> titles) =>
        string.Join('\n', titles.Select((title, index) => $"{index + 1}. {title.ReplaceLineEndings(" ")}"));

    /// <summary>The answers by place in the list asked. Anything that isn't a plain yes or no to a line asked is left out.</summary>
    public static IReadOnlyDictionary<int, bool> Parse(string reply, int asked)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        var answers = new Dictionary<int, bool>();
        if (start < 0 || end <= start)
        {
            return answers;
        }

        try
        {
            using var document = JsonDocument.Parse(reply[start..(end + 1)]);
            foreach (var answer in document.RootElement.EnumerateObject())
            {
                if (int.TryParse(answer.Name, out var number) && number >= 1 && number <= asked
                    && answer.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    answers[number - 1] = answer.Value.GetBoolean();
                }
            }
        }
        catch (JsonException)
        {
            return new Dictionary<int, bool>();
        }

        return answers;
    }

    /// <summary>Whether a task has yet to be asked about: a repeating or smart one nobody has answered for.</summary>
    public static bool Unasked(ForewordTask task) => task is { NeedsHome: null, Unparsed: false } && task.Kind != TaskKind.Once;

    public static ForewordTask Guessed(ForewordTask task, bool needsHome) => task with { NeedsHome = needsHome, NeedsHomeGuessed = true };

    public static ForewordTask Said(ForewordTask task, bool needsHome) => task with { NeedsHome = needsHome, NeedsHomeGuessed = false };
}
