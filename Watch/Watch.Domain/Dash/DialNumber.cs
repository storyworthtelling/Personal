namespace Watch.Domain.Dash;

/// <summary>
/// The one shape of number Post may hand the wrist for a call back (Release 2): digits only, perhaps after one leading
/// <c>+</c>, three to <see cref="DashLimits.Number"/> characters. No letters, pauses, waits or scheme, so nothing but a
/// plain number to ring can reach the platform's call.
/// </summary>
public static class DialNumber
{
    /// <summary>The fewest digits a number to ring may have (a short code such as 911).</summary>
    public const int FewestDigits = 3;

    public static bool IsDialable(string? number)
    {
        if (number is null || number.Length > DashLimits.Number)
        {
            return false;
        }
        var digits = number.StartsWith('+') ? number[1..] : number;
        return digits.Length >= FewestDigits && digits.All(char.IsAsciiDigit);
    }

    /// <summary>A number as Post holds it, written as the wrist may be handed it: its digits, and a leading + kept; null when it is no number.</summary>
    public static string? From(string? held)
    {
        if (string.IsNullOrWhiteSpace(held))
        {
            return null;
        }
        var trimmed = held.Trim();
        var plus = trimmed.StartsWith('+') ? "+" : string.Empty;
        var dialled = plus + new string(trimmed.Where(char.IsAsciiDigit).ToArray());
        return trimmed.Any(char.IsAsciiLetter) || !IsDialable(dialled) ? null : dialled;
    }
}
