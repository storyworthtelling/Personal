using Binding.Domain;
using Binding.Domain.Diagnostics;

namespace Binding.Tests.Guard;

/// <summary>What a phone remembers about Binding by name, spelled out so that moving one is an edit here.</summary>
public class BindingInvariantsTests
{
    [Fact]
    public void TheNamesAPhoneKeepsAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.binding", BindingIdentity.ApplicationId);
        Assert.Equal("com.storyworthtelling.binding.MainActivity", BindingIdentity.MainActivityName);
        Assert.Equal("com.storyworthtelling.binding.BindingApplication", BindingIdentity.ApplicationName);
        Assert.Equal("things.json", BindingIdentity.ThingsFile);
        Assert.Equal("smart-life.json", BindingIdentity.SmartLifeFile);
    }

    [Fact]
    public void TheHeadCarriesTheFrozenPackage()
    {
        var head = File.ReadAllText(Path.Combine(RepoPaths.Root(), "Binding", "Binding.Android", "Binding.Android.csproj"));
        Assert.Contains($"<ApplicationId>{BindingIdentity.ApplicationId}</ApplicationId>", head, StringComparison.Ordinal);
        var main = File.ReadAllText(Path.Combine(RepoPaths.Root(), "Binding", "Binding.Android", "MainActivity.cs"));
        Assert.Contains("Name = BindingIdentity.MainActivityName", main, StringComparison.Ordinal);
    }

    // Things and how they answer stay on this phone: nothing but the log's own upload may reach Drive.
    [Fact]
    public void NothingAboutTheHouseIsBackedUpByAndroid()
    {
        var application = File.ReadAllText(Path.Combine(RepoPaths.Root(), "Binding", "Binding.Android", "BindingApplication.cs"));
        Assert.Contains("AllowBackup = false", application, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryKeyActionIsListedOnce() =>
        Assert.Equal(BindingKeyActions.All.Count, BindingKeyActions.All.Distinct(StringComparer.Ordinal).Count());
}
