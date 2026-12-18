using System.Text.RegularExpressions;

namespace Pulp.Tests.Infrastructure;

/// <summary>
/// D207 — the title page shows the rating chip only; the rating source is read for the certification
/// and nothing else. A source-level guard over every field name the Wikidata client reads, so a new
/// read is a decision rather than a diff.
/// </summary>
public class WikidataReadsTheRatingOnlyTests
{
    private static readonly string[] Allowed = ["results", "bindings", "ratingLabel", "value"];

    private static readonly Regex FieldRead = new(@"\.(?:GetProperty|TryGetProperty|Text|Number|Long|Flag|Child)\(\s*""(?<name>[^""]+)""");

    [Fact]
    public void TheWikidataClientReadsOnlyTheCertification()
    {
        var file = PulpSource.Files(".cs").Single(path => Path.GetFileName(path) == "WikidataRatingClient.cs");

        var names = FieldRead.Matches(File.ReadAllText(file)).Select(match => match.Groups["name"].Value).ToList();

        Assert.True(names.Count > 0, "Found no field read in WikidataRatingClient.cs; the guard would pass vacuously.");
        Assert.Contains("ratingLabel", names);
        Assert.All(names, name => Assert.Contains(name, Allowed));
    }
}
