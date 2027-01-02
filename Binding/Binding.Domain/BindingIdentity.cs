namespace Binding.Domain;

/// <summary>
/// What a phone remembers about Binding by name, frozen from its first build (<c>BindingInvariantsTests</c>). String literals,
/// never <c>nameof</c>: renaming a class must not move a registered component or a stored file.
/// </summary>
public static class BindingIdentity
{
    public const string ApplicationId = "com.storyworthtelling.binding";

    public const string MainActivityName = ApplicationId + ".MainActivity";

    public const string ApplicationName = ApplicationId + ".BindingApplication";

    /// <summary>The things Binding knows and how each has been answering, in the app's own files. Never leaves the phone.</summary>
    public const string ThingsFile = "things.json";
}
