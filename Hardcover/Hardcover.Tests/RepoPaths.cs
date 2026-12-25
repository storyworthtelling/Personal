namespace Hardcover.Tests;

/// <summary>Where the guards read files from: walked up from the test binary to the repository root.</summary>
internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Hardcover => Path.Combine(Root, "Hardcover");

    public static string HardcoverDomain => Path.Combine(Hardcover, "Hardcover.Domain");

    public static string HardcoverAndroid => Path.Combine(Hardcover, "Hardcover.Android");

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found above the test binary.");
    }
}
