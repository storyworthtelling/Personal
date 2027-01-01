using System.Text.RegularExpressions;

namespace Hardcover.Domain.Apps;

/// <summary>Whether a string from another app is shaped like an Android package name, before anything acts on it.</summary>
public static class PackageNames
{
    private static readonly Regex Shape = new(
        @"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$", RegexOptions.Compiled);

    public static bool IsPackage(string? text) => text is { Length: <= 255 } && Shape.IsMatch(text);
}
