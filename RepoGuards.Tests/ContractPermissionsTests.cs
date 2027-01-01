using System.Text.RegularExpressions;

namespace RepoGuards.Tests;

/// <summary>
/// The cross-app contracts (audit W2). Every one of them is a signature permission, and two Android rules
/// make a half-wired one fail with no error anywhere: a broadcast sent with <c>SendBroadcast(intent, P)</c>
/// reaches only a receiver whose app <b>holds</b> P, and a component guarded by P accepts only a caller
/// that holds it. Declaring a permission does not grant it to the declaring app. So until this guard,
/// Flyleaf declared RECEIVE_HIDDEN and never received Pulp's hidden apps, Index declared RECEIVE_BALANCE
/// and never received a balance, and Post never held the permission it sent under.
///
/// <para>The rule now is one file per head, <c>ContractPermissions.cs</c>, that both <b>declares</b>
/// (signature level) and <b>requests</b> every contract permission the head takes part in, from either
/// end. Declaring it in both apps also means the permission exists whichever app is installed first.
/// Each row below names the head, the constant that head uses and the value it must resolve to, so the
/// two ends are checked against one string rather than against each other's copies.</para>
/// </summary>
public partial class ContractPermissionsTests
{
    private const string Balance = "com.storyworthtelling.ledger.RECEIVE_BALANCE";
    private const string Usage = "com.storyworthtelling.ledger.RECEIVE_USAGE";
    private const string Budget = "com.storyworthtelling.constitution.RECEIVE_BUDGET";
    private const string Hidden = "com.storyworthtelling.focusphone.launcher.RECEIVE_HIDDEN";
    private const string LockedOpen = "com.storyworthtelling.focusphone.launcher.RECEIVE_LOCKED_OPEN";
    private const string Sessions = "com.storyworthtelling.pulp.RECEIVE_SESSIONS";
    private const string Paper = "com.storyworthtelling.focusphone.camera.READ_PAPER";
    private const string Darkroom = "com.storyworthtelling.focusphone.camera.SEND_TO_DARKROOM";
    private const string FromPlate = "com.storyworthtelling.focusphone.communication.SEND_FROM_PLATE";
    private const string PostUndo = "com.storyworthtelling.focusphone.communication.RECEIVE_POST_UNDO";
    private const string PostAdded = "com.storyworthtelling.dailyloader.RECEIVE_POST_ADDED";
    private const string PostAsks = "com.storyworthtelling.dailyloader.RECEIVE_POST_ASKS";
    private const string Newsletters = "com.storyworthtelling.dailyloader.RECEIVE_NEWSLETTERS";
    private const string PostWork = "com.storyworthtelling.dailyloader.RECEIVE_POST_WORK";
    private const string CallerBrief = "com.storyworthtelling.focusphone.communication.CALLER_BRIEF";
    private const string VaultHandover = "com.storyworthtelling.hardcover.RECEIVE_VAULT_HANDOVER";
    private const string HardcoverState = "com.storyworthtelling.hardcover.READ_STATE";
    private const string OpenAdmin = "com.storyworthtelling.hardcover.OPEN_ADMIN";
    private const string ShelfNews = "com.storyworthtelling.hardcover.RECEIVE_SHELF_NEWS";
    private const string RequestSuspend = "com.storyworthtelling.hardcover.REQUEST_SUSPEND";
    private const string RelayRing = "com.storyworthtelling.hardcover.RELAY_RING";

    private const string Post = "FocusPhone/Post.Android";
    private const string Flyleaf = "FocusPhone/Flyleaf.Android";
    private const string Plate = "FocusPhone/Plate.Android";
    private const string Index = "Ledger/Ledger.Android";
    private const string Pulp = "Pulp/Pulp.Android";
    private const string Constitution = "Constitution/Constitution.Android";
    private const string Foreword = "Foreword/Foreword.Android";
    private const string Hardcover = "Hardcover/Hardcover.Android";

    /// <summary>Every contract, from both ends: (head, the constant it names, what that constant must be).</summary>
    public static readonly (string Head, string Constant, string Value)[] Contracts =
    [
        (Post, "IndexHandoff.Permission", Balance),
        (Index, "IndexIdentity.BalancePermission", Balance),
        (Pulp, "IndexUsageContract.Permission", Usage),
        (Index, "IndexIdentity.UsagePermission", Usage),
        (Index, "ConstitutionBudgetContract.Permission", Budget),
        (Constitution, "ConstitutionIdentity.BudgetPermission", Budget),
        (Pulp, "HiddenAppsHandOff.Permission", Hidden),
        (Flyleaf, "HiddenAppsHandoff.Permission", Hidden),
        (Pulp, "LockedOpenHandOff.Permission", LockedOpen),
        (Flyleaf, "LockedOpenHandoff.Permission", LockedOpen),
        (Flyleaf, "PlaybackSessionHandoff.Permission", Sessions),
        (Pulp, "SessionHandOff.Permission", Sessions),
        (Plate, "ReadRequest.PaperPermission", Paper),
        (Post, "ReadRequest.PaperPermission", Paper),
        (Index, "PlateStatementRead.Permission", Paper),
        (Plate, "DarkroomIntake.Permission", Darkroom),
        (Post, "DarkroomIntake.Permission", Darkroom),
        (Plate, "PostSend.Permission", FromPlate),
        (Post, "PostSend.Permission", FromPlate),
        (Post, "PostAddedContract.Permission", PostAdded),
        (Foreword, "ForewordIdentity.PostAddedPermission", PostAdded),
        (Index, "ForewordListContract.Permission", PostAdded),
        (Post, "PostAsksContract.Permission", PostAsks),
        (Foreword, "ForewordIdentity.PostAsksPermission", PostAsks),
        (Post, "NewsletterContract.Permission", Newsletters),
        (Foreword, "ForewordIdentity.NewsletterPermission", Newsletters),
        (Post, "MessageWorkContract.Permission", PostWork),
        (Foreword, "ForewordIdentity.PostWorkPermission", PostWork),
        (Post, "PostUndoContract.Permission", PostUndo),
        (Foreword, "PostUndoContract.Permission", PostUndo),
        (Flyleaf, "CallerBriefContract.Permission", CallerBrief),
        (Post, "CallerBriefContract.Permission", CallerBrief),
        (Flyleaf, "HardcoverContract.VaultHandoverPermission", VaultHandover),
        (Hardcover, "HardcoverContract.VaultHandoverPermission", VaultHandover),
        (Flyleaf, "HardcoverContract.ReadStatePermission", HardcoverState),
        (Hardcover, "HardcoverContract.ReadStatePermission", HardcoverState),
        (Flyleaf, "HardcoverContract.OpenAdminPermission", OpenAdmin),
        (Hardcover, "HardcoverContract.OpenAdminPermission", OpenAdmin),
        // Release 3: Flyleaf tells Hardcover what only the home hears, asks Suspend too, and has it start the ring.
        (Flyleaf, "HardcoverContract.ShelfNewsPermission", ShelfNews),
        (Hardcover, "HardcoverContract.ShelfNewsPermission", ShelfNews),
        (Flyleaf, "HardcoverContract.RequestSuspendPermission", RequestSuspend),
        (Hardcover, "HardcoverContract.RequestSuspendPermission", RequestSuspend),
        (Flyleaf, "HardcoverContract.RelayRingPermission", RelayRing),
        (Hardcover, "HardcoverContract.RelayRingPermission", RelayRing),
        // And it takes Pulp's hand-offs on as Flyleaf passes them (H52), sending Pulp a closing reading itself.
        (Hardcover, "LockedOpenHandoff.Permission", LockedOpen),
        (Hardcover, "HiddenAppsHandoff.Permission", Hidden),
        (Hardcover, "PlaybackSessionHandoff.Permission", Sessions),
    ];

    /// <summary>Heads that ask whether a peer is installed before sending, and the peer they ask about.</summary>
    public static readonly (string Head, string Package)[] Senders =
    [
        (Post, "com.storyworthtelling.ledger"),
        (Post, "com.storyworthtelling.dailyloader"),
        (Foreword, "com.storyworthtelling.focusphone.communication"),
        (Pulp, "com.storyworthtelling.ledger"),
        (Pulp, "com.storyworthtelling.focusphone.launcher"),
        (Index, "com.storyworthtelling.constitution"),
        (Index, "com.storyworthtelling.dailyloader"),
        (Flyleaf, "com.storyworthtelling.pulp"),
        (Flyleaf, "com.storyworthtelling.focusphone.communication"),
        (Post, "com.storyworthtelling.focusphone.launcher"),
        (Flyleaf, "com.storyworthtelling.hardcover"),
        (Hardcover, "com.storyworthtelling.pulp"),
    ];

    public static IEnumerable<object[]> Heads() => Contracts.Select(row => row.Head).Distinct().Select(head => new object[] { head });

    public static IEnumerable<object[]> Rows() => Contracts.Select(row => new object[] { row.Head, row.Constant, row.Value });

    [Fact]
    public void EveryContractHasTwoEnds()
    {
        foreach (var group in Contracts.GroupBy(row => row.Value))
        {
            Assert.True(group.Select(row => row.Head).Distinct().Count() >= 2, $"{group.Key} is named by only one head.");
        }
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void EachEndNamesTheSameString(string head, string constant, string value)
    {
        Assert.True(Resolve(constant) == value, $"{head} names {constant}, which isn’t {value}.");
    }

    [Theory]
    [MemberData(nameof(Heads))]
    public void EachHeadDeclaresAndRequestsItsContractsInOneFile(string head)
    {
        var path = Path.Combine(Root(head), "ContractPermissions.cs");
        Assert.True(File.Exists(path), $"{head} has no ContractPermissions.cs.");
        var source = File.ReadAllText(path);

        foreach (var (_, constant, _) in Contracts.Where(row => row.Head == head))
        {
            Assert.Contains($"[assembly: Permission(Name = {constant}, ProtectionLevel = Protection.Signature)]", source);
            Assert.Contains($"[assembly: UsesPermission(Name = {constant})]", source);
        }

        var declared = DeclaredCustom().Matches(source).Count;
        Assert.True(declared == Contracts.Count(row => row.Head == head), $"{head}’s ContractPermissions.cs declares a permission the table doesn’t list.");
    }

    [Theory]
    [MemberData(nameof(Heads))]
    public void NoOtherFileInTheHeadDeclaresOrRequestsAContractPermission(string head)
    {
        var constants = Contracts.Where(row => row.Head == head).Select(row => row.Constant).ToList();
        var offenders = Sources(head)
            .Where(file => Path.GetFileName(file) != "ContractPermissions.cs")
            .Where(file =>
            {
                var text = File.ReadAllText(file);
                return DeclaredCustom().IsMatch(text)
                    || constants.Any(constant => text.Contains($"UsesPermission({constant})") || text.Contains($"UsesPermission(Name = {constant})"));
            })
            .Select(file => Path.GetRelativePath(GuardScan.RepoRoot(), file))
            .ToList();

        Assert.True(offenders.Count == 0, "Contract permissions belong in ContractPermissions.cs:\n" + string.Join("\n", offenders));

        var manifests = Directory.EnumerateFiles(Root(head), "AndroidManifest.xml", SearchOption.AllDirectories).Where(Kept);
        Assert.DoesNotContain(manifests, manifest => File.ReadAllText(manifest).Contains("<permission ", StringComparison.Ordinal));
    }

    /// <summary>A broadcast is sent under, and a component guarded by, only a permission the head holds.</summary>
    [Theory]
    [MemberData(nameof(Heads))]
    public void EverySendAndEveryGuardNamesAPermissionTheHeadHolds(string head)
    {
        var held = Contracts.Where(row => row.Head == head).Select(row => row.Constant).ToHashSet();
        var named = Sources(head)
            .SelectMany(file => SentUnder().Matches(File.ReadAllText(file)).Concat(GuardedBy().Matches(File.ReadAllText(file))))
            .Select(match => match.Groups["constant"].Value.Trim())
            .Where(constant => !IsPlatform(constant))
            .ToList();

        var unheld = named.Where(constant => !held.Contains(constant)).Distinct().ToList();
        Assert.True(unheld.Count == 0, $"{head} sends under or is guarded by a permission it doesn’t hold: {string.Join(", ", unheld)}");
    }

    /// <summary>
    /// SendBroadcast reports nothing (09 L1), so every courier checks first and logs the outcome, and every broadcast
    /// carries a version (09 L2). <see cref="Storyworthtelling.Diagnostics.ContractBroadcast"/> holds the rules.
    /// </summary>
    [Theory]
    [MemberData(nameof(Heads))]
    public void EveryContractSendChecksFirstCarriesAVersionAndLogsItsOutcome(string head)
    {
        var senders = Sources(head).Where(file => SentUnder().IsMatch(File.ReadAllText(file))).ToList();
        foreach (var file in senders)
        {
            var text = File.ReadAllText(file);
            var name = Path.GetFileName(file);
            Assert.True(text.Contains("ContractBroadcast.Before(", StringComparison.Ordinal) || text.Contains("ContractCourier.Before(", StringComparison.Ordinal),
                $"{name} sends without checking the receiver first.");
            Assert.True(text.Contains("ContractBroadcast.VersionExtra, ContractBroadcast.Version", StringComparison.Ordinal), $"{name} sends without a version.");
            Assert.True(text.Contains("ContractBroadcast.SendLine(", StringComparison.Ordinal), $"{name} doesn’t log how the send went.");
        }
    }

    [Theory]
    [MemberData(nameof(Heads))]
    public void EveryContractReceiverReadsTheVersionAndLogsTheReceipt(string head)
    {
        var receivers = Sources(head)
            .Where(file => GuardedBy().Matches(File.ReadAllText(file))
                .Any(match => match.Value.StartsWith("[BroadcastReceiver(", StringComparison.Ordinal) && !IsPlatform(match.Groups["constant"].Value.Trim())))
            .ToList();
        foreach (var file in receivers)
        {
            var text = File.ReadAllText(file);
            var name = Path.GetFileName(file);
            Assert.True(text.Contains("ContractBroadcast.ReadVersion(", StringComparison.Ordinal), $"{name} doesn’t read the version.");
            Assert.True(text.Contains("ContractBroadcast.Accepts(", StringComparison.Ordinal), $"{name} would read a newer version as its own.");
            Assert.True(text.Contains("ContractBroadcast.ReceiptLine(", StringComparison.Ordinal), $"{name} doesn’t log what arrived.");
        }
    }

    [Fact]
    public void TheVersionGuardsReachEverySenderAndReceiver()
    {
        var senders = Contracts.Select(row => row.Head).Distinct()
            .SelectMany(Sources).Count(file => SentUnder().IsMatch(File.ReadAllText(file)));
        var receivers = Contracts.Select(row => row.Head).Distinct()
            .SelectMany(Sources).Count(file => GuardedBy().Matches(File.ReadAllText(file))
                .Any(match => match.Value.StartsWith("[BroadcastReceiver(", StringComparison.Ordinal) && !IsPlatform(match.Groups["constant"].Value.Trim())));

        // Post (three, with the list of what it added and the newsletters), Index (two, with its statement list), Pulp (four, with the
        // timed release), Flyleaf send; Flyleaf (three, with the timed release), Pulp, Index (two), Constitution, Foreword (two, with the
        // newsletters) and Post (one) receive; Foreword sends too. The caller brief adds a sender and a receiver at each end:
        // Flyleaf's courier and reply receiver, Post's receiver (which answers, so it sends too). A message turned into a task or
        // a chore adds Post's courier and Foreword's receiver. The vault hand-over to Hardcover adds Flyleaf's courier and
        // Hardcover's receiver. What mail and flyers ask for adds Post's courier and Foreword's receiver. Hardcover's release 3
        // adds Flyleaf's link and its forwarder of Pulp's hand-offs, Hardcover's closing reading to Pulp, and Hardcover's
        // receivers for the shelf news, Suspend too, the ring and the three hand-offs Flyleaf passes on.
        Assert.Equal(19, senders);
        Assert.Equal(21, receivers);
    }

    /// <summary>Post's list for Foreword is pinned on every name, not only the permission: package, receiver class, action and the permission.</summary>
    [Fact]
    public void PostsListForForewordNamesTheSameReceiverOnBothEnds()
    {
        foreach (var (post, foreword) in new[]
        {
            ("PostAddedContract.Package", "ForewordIdentity.ApplicationId"),
            ("PostAddedContract.Receiver", "ForewordIdentity.PostAddedReceiver"),
            ("PostAddedContract.Action", "ForewordIdentity.PostAddedAction"),
            ("PostAddedContract.Permission", "ForewordIdentity.PostAddedPermission"),
            ("ForewordListContract.Package", "ForewordIdentity.ApplicationId"),
            ("ForewordListContract.Receiver", "ForewordIdentity.PostAddedReceiver"),
            ("ForewordListContract.Action", "ForewordIdentity.PostAddedAction"),
            ("ForewordListContract.Permission", "ForewordIdentity.PostAddedPermission"),
            ("PostAsksContract.Package", "ForewordIdentity.ApplicationId"),
            ("PostAsksContract.Receiver", "ForewordIdentity.PostAsksReceiver"),
            ("PostAsksContract.Action", "ForewordIdentity.PostAsksAction"),
            ("PostAsksContract.Permission", "ForewordIdentity.PostAsksPermission"),
            ("PostAsksContract.AsksExtra", "ForewordIdentity.PostAsksExtra"),
            ("NewsletterContract.Package", "ForewordIdentity.ApplicationId"),
            ("NewsletterContract.Receiver", "ForewordIdentity.NewsletterReceiver"),
            ("NewsletterContract.Action", "ForewordIdentity.NewsletterAction"),
            ("NewsletterContract.Permission", "ForewordIdentity.NewsletterPermission"),
            ("MessageWorkContract.Package", "ForewordIdentity.ApplicationId"),
            ("MessageWorkContract.Receiver", "ForewordIdentity.PostWorkReceiver"),
            ("MessageWorkContract.Action", "ForewordIdentity.PostWorkAction"),
            ("MessageWorkContract.Permission", "ForewordIdentity.PostWorkPermission"),
        })
        {
            Assert.True(Resolve(post) == Resolve(foreword), $"{post} and {foreword} name different things.");
        }
    }

    /// <summary>Foreword's request to Post is pinned on every name too. Both ends name the contract alike, so the files are read directly.</summary>
    [Fact]
    public void ForewordsUndoRequestNamesTheSameReceiverOnBothEnds()
    {
        var post = File.ReadAllText(Path.Combine(GuardScan.RepoRoot(), "FocusPhone", "Codex.Domain", "Post", "PostAdded.cs"));
        var foreword = File.ReadAllText(Path.Combine(GuardScan.RepoRoot(), "Foreword", "Foreword.Domain", "Identity", "ForewordIdentity.cs"));
        foreach (var member in new[] { "Package", "Receiver", "Action", "Permission", "IdsExtra" })
        {
            var pattern = new Regex(@"class " + "PostUndoContract" + @"\b[\s\S]*?const string " + member + @"\s*=\s*(?<expr>[^;]+);");
            Assert.True(pattern.Match(post).Groups["expr"].Value == pattern.Match(foreword).Groups["expr"].Value,
                $"PostUndoContract.{member} differs between Post and Foreword.");
        }
    }

    [Fact]
    public void EveryContractSendIsInTheTable()
    {
        var heads = Directory.EnumerateFiles(GuardScan.RepoRoot(), "*.csproj", SearchOption.AllDirectories)
            .Where(Kept)
            .Where(project => Path.GetFileName(Path.GetDirectoryName(project)!).EndsWith(".Android", StringComparison.Ordinal))
            .Select(project => Path.GetRelativePath(GuardScan.RepoRoot(), Path.GetDirectoryName(project)!).Replace('\\', '/'))
            .Where(head => !head.StartsWith("Watch/", StringComparison.Ordinal));

        var missing = heads
            .Where(head => !Contracts.Any(row => row.Head == head))
            .Where(head => Sources(head).Any(file => SentUnder().IsMatch(File.ReadAllText(file))))
            .ToList();

        Assert.True(missing.Count == 0, "A head sends under a permission and isn’t in the contract table: " + string.Join(", ", missing));
    }

    [Fact]
    public void EverySenderCanSeeThePeerItAsksAbout()
    {
        foreach (var (head, package) in Senders)
        {
            var sources = Sources(head).Select(File.ReadAllText).ToList();
            var manifests = Directory.EnumerateFiles(Root(head), "AndroidManifest.xml", SearchOption.AllDirectories).Where(Kept).Select(File.ReadAllText);
            var seesAll = sources.Any(text => text.Contains("Manifest.Permission.QueryAllPackages", StringComparison.Ordinal));
            var queries = manifests.Any(text => text.Contains($"<package android:name=\"{package}\" />", StringComparison.Ordinal));
            Assert.True(seesAll || queries, $"{head} asks whether {package} is installed but can’t see it (no <queries> entry).");
        }
    }

    [Fact]
    public void TheGuardSeesASendAndAGuard()
    {
        Assert.Equal("Thing.Permission", SentUnder().Match("context.SendBroadcast(intent, Thing.Permission);").Groups["constant"].Value);
        Assert.Equal("Thing.Permission", SentUnder().Match("context.SendOrderedBroadcast(\n intent,\n Thing.Permission,\n x)").Groups["constant"].Value);
        Assert.Equal("Thing.Permission", GuardedBy().Match("[BroadcastReceiver(\n    Exported = true,\n    Permission = Thing.Permission)]").Groups["constant"].Value);
        Assert.True(IsPlatform(GuardedBy().Match("[Service(Permission = \"android.permission.BIND_DEVICE_ADMIN\")]").Groups["constant"].Value));
        Assert.Equal("A.Id + \".RECEIVE\"", GuardedBy().Match("[BroadcastReceiver(Permission = A.Id + \".RECEIVE\")]").Groups["constant"].Value.Trim());
        Assert.True(DeclaredCustom().IsMatch("[assembly: Permission(Name = A.B, ProtectionLevel = Protection.Signature)]"));
        Assert.Equal("a.b.c.READ", Resolve("ContractPermissionsTestsSample.Read"));
    }

    // ---- helpers ----

    private static string Resolve(string constant)
    {
        var dot = constant.IndexOf('.');
        return Evaluate(constant[..dot], constant[(dot + 1)..], 0);
    }

    // A const string is a literal, another const, or a sum of them; that is every shape the contracts use.
    private static string Evaluate(string type, string member, int depth)
    {
        Assert.True(depth < 8, $"{type}.{member} doesn’t resolve.");
        var definition = new Regex(@"const string " + Regex.Escape(member) + @"\s*=\s*(?<expr>[^;]+);");
        // Read inside the type's own body: a file may hold several types, each with its own Package, and
        // two types of one name live in two heads, so a match outside the body depends on file order.
        var expression = AllSources()
            .Select(File.ReadAllText)
            .SelectMany(text => Bodies(text, type))
            .Select(body => definition.Match(body))
            .FirstOrDefault(match => match.Success)?.Groups["expr"].Value;
        Assert.True(expression is not null, $"No const {type}.{member} found.");

        return string.Concat(expression!.Split('+').Select(part => part.Trim()).Select(part =>
            part.StartsWith('"') ? part.Trim('"')
            : part.Contains('.') ? Evaluate(part[..part.LastIndexOf('.')].Split('.')[^1], part[(part.LastIndexOf('.') + 1)..], depth + 1)
            : Evaluate(type, part, depth + 1)));
    }

    // Every body of a class, record or struct with this name in a file, braces counted from its opening one.
    private static IEnumerable<string> Bodies(string text, string type)
    {
        foreach (Match declaration in Regex.Matches(text, @"\b(class|record|struct)\s+" + Regex.Escape(type) + @"\b"))
        {
            var open = text.IndexOf('{', declaration.Index);
            if (open < 0)
            {
                continue;
            }

            var depth = 0;
            for (var i = open; i < text.Length; i++)
            {
                depth += text[i] == '{' ? 1 : text[i] == '}' ? -1 : 0;
                if (depth == 0)
                {
                    yield return text[open..(i + 1)];
                    break;
                }
            }
        }
    }

    private static List<string>? allSources;

    private static List<string> AllSources() => allSources ??= Directory
        .EnumerateFiles(GuardScan.RepoRoot(), "*.cs", SearchOption.AllDirectories)
        .Where(Kept)
        .ToList();

    private static IEnumerable<string> Sources(string head) =>
        Directory.EnumerateFiles(Root(head), "*.cs", SearchOption.AllDirectories).Where(Kept);

    private static string Root(string head) => Path.Combine(GuardScan.RepoRoot(), head.Replace('/', Path.DirectorySeparatorChar));

    // The platform's own permissions (BIND_DEVICE_ADMIN, BROADCAST_SMS, ...) are the platform's to hold.
    private static bool IsPlatform(string constant) =>
        constant.StartsWith("\"android.permission.", StringComparison.Ordinal) || constant.StartsWith("Manifest.Permission.", StringComparison.Ordinal);

    private static bool Kept(string path) =>
        !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj");

    [GeneratedRegex(@"\[assembly:\s*Permission\(Name\s*=")]
    private static partial Regex DeclaredCustom();

    [GeneratedRegex(@"Send(?:Ordered)?Broadcast\(\s*\w+\s*,\s*(?<constant>[^,)]+)")]
    private static partial Regex SentUnder();

    [GeneratedRegex(@"\[(?:BroadcastReceiver|Activity|Service)\([^\]]*?\bPermission\s*=\s*(?<constant>[^,)]+)")]
    private static partial Regex GuardedBy();
}

/// <summary>A sample for <see cref="ContractPermissionsTests.TheGuardSeesASendAndAGuard"/>'s resolver.</summary>
internal static class ContractPermissionsTestsSample
{
    public const string Package = "a.b";
    public const string Read = Package + ".c" + ".READ";
}
