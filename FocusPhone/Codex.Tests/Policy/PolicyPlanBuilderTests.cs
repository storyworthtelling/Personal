using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Policy;

public class PolicyPlanBuilderTests
{
    private static PolicyContext DefaultContext(
        bool finalized = false,
        IEnumerable<string>? browserPackages = null,
        IEnumerable<string>? otherHomePackages = null,
        IEnumerable<string>? neverVisiblePackages = null,
        bool adminModeActive = false,
        IEnumerable<string>? blockedPackages = null,
        string? systemRecentsPackage = null,
        bool hotspotOpen = false,
        IEnumerable<string>? unapprovedPackages = null,
        IEnumerable<string>? signInSites = null) =>
        new(
            OwnPackages: PolicyContext.FocusPhonePackages,
            BrowserPackages: (browserPackages ?? ["com.android.chrome"]).ToHashSet(),
            OtherHomePackages: (otherHomePackages ?? ["com.google.android.apps.nexuslauncher"]).ToHashSet(),
            DebuggingLockedDown: finalized,
            NeverVisiblePackages: (neverVisiblePackages ?? []).ToHashSet(),
            AdminModeActive: adminModeActive,
            SystemRecentsPackage: systemRecentsPackage,
            BlockedPackages: blockedPackages?.ToHashSet(),
            HotspotOpen: hotspotOpen,
            UnapprovedPackages: unapprovedPackages?.ToHashSet(),
            SignInSites: signInSites?.ToList());

    [Fact]
    public void AnUnapprovedAppIsSuspended()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(unapprovedPackages: ["com.example.new"]));
        Assert.Contains("com.example.new", plan.SuspendedPackages);
    }

    [Fact]
    public void AdminModeDoesNotReleaseAnUnapprovedApp()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: true, unapprovedPackages: ["com.example.new"]));
        Assert.Contains("com.example.new", plan.SuspendedPackages);
    }

    [Fact]
    public void TheOwnersAppsAndThePlayStoreAreNeverSuspendedForWantOfApproval()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(unapprovedPackages: [PolicyContext.PlayStorePackage, PolicyContext.SettingsPackage]));
        Assert.DoesNotContain(PolicyContext.PlayStorePackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.SettingsPackage, plan.SuspendedPackages);
    }

    [Fact]
    public void NoAppMayStartAVpnAroundTheFilteringDns()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());
        Assert.Contains(AndroidUserRestrictions.NoConfigVpn, plan.UserRestrictions);
    }

    [Fact]
    public void InstallingFromUnknownSourcesStaysRestricted()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());
        Assert.Contains(AndroidUserRestrictions.NoInstallUnknownSources, plan.UserRestrictions);
    }

    [Fact]
    public void AdminModeDoesNotLiftTheVpnOrSideloadRestrictions()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: true));
        Assert.Contains(AndroidUserRestrictions.NoConfigVpn, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoInstallUnknownSources, plan.UserRestrictions);
    }

    [Fact]
    public void TheHotspotIsRestrictedWhileTheGateIsClosed()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(hotspotOpen: false));

        Assert.Contains(AndroidUserRestrictions.NoConfigTethering, plan.UserRestrictions);
        Assert.DoesNotContain(AndroidUserRestrictions.NoConfigTethering, AndroidUserRestrictions.ToClear(plan.UserRestrictions));
    }

    [Fact]
    public void TheHotspotRestrictionIsLiftedWhileTheGateIsOpen()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(hotspotOpen: true));

        Assert.DoesNotContain(AndroidUserRestrictions.NoConfigTethering, plan.UserRestrictions);
        // The restriction stays on the device until it is cleared, so an open gate has to clear it.
        Assert.Contains(AndroidUserRestrictions.NoConfigTethering, AndroidUserRestrictions.ToClear(plan.UserRestrictions));
    }

    [Fact]
    public void AdminModeDoesNotOpenTheHotspot()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: true, hotspotOpen: false));

        Assert.Contains(AndroidUserRestrictions.NoConfigTethering, plan.UserRestrictions);
    }

    [Fact]
    public void Plan_IncludesCoreRestrictions()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        // Block escaping the lockdown; keep time automatic.
        Assert.Contains(AndroidUserRestrictions.NoSafeBoot, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoFactoryReset, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoConfigDateTime, plan.UserRestrictions);
    }

    [Fact]
    public void Plan_RestrictsUnknownSourcesButAllowsUninstalling()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        // Unknown sources are restricted (owner's ruling, Dec 2026); uninstalling stays open.
        Assert.Contains(AndroidUserRestrictions.NoInstallUnknownSources, plan.UserRestrictions);
        Assert.DoesNotContain(AndroidUserRestrictions.NoUninstallApps, plan.UserRestrictions);
    }

    [Fact]
    public void RestrictionsToClear_IncludesRetiredUninstallBlock_ThatAnEarlierBuildMayHaveLeftSet()
    {
        // AddUserRestriction persists on the device until cleared, so a restriction dropped from the
        // plan stays in force forever unless something removes it (silent uninstall was refused with
        // DELETE_FAILED_USER_RESTRICTED for exactly this reason).
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        var toClear = AndroidUserRestrictions.ToClear(plan.UserRestrictions);

        Assert.Contains(AndroidUserRestrictions.NoUninstallApps, toClear);
        Assert.Contains(AndroidUserRestrictions.NoControlApps, toClear);
        Assert.DoesNotContain(AndroidUserRestrictions.NoSafeBoot, toClear);
    }

    [Fact]
    public void RestrictionsToClear_NeverClearsAPlannedRestriction()
    {
        var toClear = AndroidUserRestrictions.ToClear([AndroidUserRestrictions.NoUninstallApps]);

        Assert.DoesNotContain(AndroidUserRestrictions.NoUninstallApps, toClear);
    }

    [Fact]
    public void NeverVisiblePackages_AreSuspended_AndNotReleasedByTheAllowlist()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            neverVisiblePackages: ["com.tinder", "com.king.candycrushsaga"]));

        Assert.Contains("com.tinder", plan.SuspendedPackages);
        Assert.Contains("com.king.candycrushsaga", plan.SuspendedPackages);
    }

    // Owner's ruling (audit W7): accounts cannot be added or removed outside Admin mode. This reverses the
    // earlier "never restrict account modification" guard; Admin mode is the way to add or remove an account.
    [Fact]
    public void Plan_RestrictsAccountModificationOutsideAdminMode()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(finalized: true));

        Assert.Contains(AndroidUserRestrictions.NoModifyAccounts, plan.UserRestrictions);
    }

    [Fact]
    public void AdminMode_LiftsTheAccountRestriction_AndThePolicyPassClearsIt()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(finalized: true, adminModeActive: true));

        Assert.DoesNotContain(AndroidUserRestrictions.NoModifyAccounts, plan.UserRestrictions);
        // Android keeps a restriction until it is cleared, so leaving it out of the plan is not enough.
        Assert.Contains(AndroidUserRestrictions.NoModifyAccounts, AndroidUserRestrictions.ToClear(plan.UserRestrictions));
    }

    [Fact]
    public void DebuggingRestriction_AbsentBeforeCutoverFinalization()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(finalized: false));

        Assert.DoesNotContain(AndroidUserRestrictions.NoDebuggingFeatures, plan.UserRestrictions);
    }

    [Fact]
    public void DebuggingRestriction_PresentAfterCutoverFinalization()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(finalized: true));

        Assert.Contains(AndroidUserRestrictions.NoDebuggingFeatures, plan.UserRestrictions);
    }

    [Fact]
    public void BrowserPackages_AreSuspended()
    {
        // Every browser except the login browser (kept for OAuth Custom Tabs).
        var plan = PolicyPlanBuilder.Build(DefaultContext(browserPackages: ["org.mozilla.firefox", "com.brave.browser"]));

        Assert.Contains("org.mozilla.firefox", plan.SuspendedPackages);
        Assert.Contains("com.brave.browser", plan.SuspendedPackages);
    }

    [Fact]
    public void OtherHomePackages_AreSuspended()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Contains("com.google.android.apps.nexuslauncher", plan.SuspendedPackages);
    }

    [Fact]
    public void OwnPackages_AreNeverSuspended_EvenWhenDetectedAsBrowserOrHome()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            browserPackages: ["com.android.chrome", PolicyContext.LauncherPackage],
            otherHomePackages: [PolicyContext.LauncherPackage]));

        Assert.DoesNotContain(PolicyContext.LauncherPackage, plan.SuspendedPackages);
    }

    [Theory]
    [InlineData("com.storyworthtelling.hardcover")]
    [InlineData("com.storyworthtelling.pulp")]
    public void NoAppOfTheSuiteIsSuspended_EvenOneOutsideTheFourHeadsThatAnswersLinks(string package)
    {
        // Hardcover registers a browser, and every browser is suspended: with only the four FocusPhone heads
        // exempt, Flyleaf suspended Hardcover and its Admin screen opened onto "Blocked by policy".
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            browserPackages: ["com.android.chrome", package],
            otherHomePackages: [package],
            neverVisiblePackages: [package],
            unapprovedPackages: [package]));

        Assert.DoesNotContain(package, plan.SuspendedPackages);
        Assert.Contains("com.android.chrome", plan.SuspendedPackages);
    }

    [Fact]
    public void HardcoverIsReleasedEvenThoughItHasNoLauncherEntry()
    {
        // Only launchable apps and the runnable list are un-suspended, and Hardcover has no launcher entry, so one
        // suspended by an earlier pass stayed suspended until the plan named it.
        var plan = PolicyPlanBuilder.Build(DefaultContext(browserPackages: ["com.android.chrome", PolicyContext.HardcoverPackage]));

        Assert.Contains(PolicyContext.HardcoverPackage, plan.RunnablePackages);
        Assert.DoesNotContain(PolicyContext.HardcoverPackage, plan.SuspendedPackages);
    }

    [Fact]
    public void PlayStore_IsNotSuspended()
    {
        // Suspending the Play Store would break background auto-updates, so it is excluded from
        // the suspend candidate set regardless of how it was detected.
        var plan = PolicyPlanBuilder.Build(DefaultContext(otherHomePackages: ["com.android.vending"]));

        Assert.DoesNotContain("com.android.vending", plan.SuspendedPackages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlayStore_IsUnhidden_SoItLaunchesAgain_InEveryMode(bool adminModeActive)
    {
        // An earlier build hid the Play Store with setApplicationHidden. That state is stored on
        // the device and outlives the code that set it, so removing the hide was not enough: the
        // plan has to say, on every pass, that the Play Store is to be shown again.
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: adminModeActive));

        Assert.Contains(PolicyContext.PlayStorePackage, plan.UnhiddenPackages);
        Assert.DoesNotContain(PolicyContext.PlayStorePackage, plan.SuspendedPackages);
    }

    [Fact]
    public void SettingsPackage_IsNotSuspended_EvenIfDetectedAsABrowser()
    {
        // The platform refuses to suspend it regardless, and it can surface in the
        // browser-resolving package query on some OEM builds via a deep-link handler.
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            browserPackages: [PolicyContext.SettingsPackage, "com.android.chrome"]));

        Assert.DoesNotContain(PolicyContext.SettingsPackage, plan.SuspendedPackages);
    }

    [Fact]
    public void CutoverAllowlistedApps_AreNeverSuspended_EvenIfDetectedAsBrowsers()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            browserPackages: [PolicyContext.GitHubPackage, PolicyContext.MapsPackage]));

        Assert.DoesNotContain(PolicyContext.GitHubPackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.GeminiPackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.MapsPackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.RemarkablePackage, plan.SuspendedPackages);
    }

    [Fact]
    public void CutoverAllowlistedApps_AreCarriedAsRunnable_SoAQuarantinedAppIsReleased()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Contains(PolicyContext.GitHubPackage, plan.RunnablePackages);
        Assert.Contains(PolicyContext.GeminiPackage, plan.RunnablePackages);
        Assert.Contains(PolicyContext.MapsPackage, plan.RunnablePackages);
        Assert.Contains(PolicyContext.RemarkablePackage, plan.RunnablePackages);
    }

    [Fact]
    public void LoginBrowser_IsSuspended_OutsideAdminMode_LikeAnyOtherBrowser()
    {
        // An allowlisted app (Maps, GitHub, Gemini, reMarkable) must not be able to reach Chrome for
        // an ordinary in-app link just because it's on the cutover allowlist — Chrome is suspended
        // like every other browser unless the owner has deliberately opened an Admin session.
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            browserPackages: [PolicyContext.LoginBrowserPackage, "org.mozilla.firefox"],
            adminModeActive: false));

        Assert.Contains(PolicyContext.LoginBrowserPackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.LoginBrowserPackage, plan.RunnablePackages);
        Assert.Contains("org.mozilla.firefox", plan.SuspendedPackages);
    }

    // Chrome keeps the sign-ins of an Admin session, where it can reach the banks and Google that a web view can't.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TheRestrictedBrowserOffersCustomTabs_OnlyOutsideAdminMode(bool adminModeActive, bool offers)
    {
        Assert.Equal(offers, PolicyPlanBuilder.Build(DefaultContext(adminModeActive: adminModeActive)).OffersCustomTabs);
    }

    [Fact]
    public void LoginBrowser_IsRunnable_OnlyWhileAdminModeIsActive()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            browserPackages: [PolicyContext.LoginBrowserPackage, "org.mozilla.firefox"],
            adminModeActive: true));

        // The login browser is un-suspended for OAuth Custom Tabs during the owner's Admin session;
        // other browsers stay suspended even then.
        Assert.DoesNotContain(PolicyContext.LoginBrowserPackage, plan.SuspendedPackages);
        Assert.Contains(PolicyContext.LoginBrowserPackage, plan.RunnablePackages);
        Assert.Contains("org.mozilla.firefox", plan.SuspendedPackages);
    }

    [Fact]
    public void LoginBrowser_DoesNotBlockNonAllowlistedUrls_OutsideAdminMode()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: false));

        Assert.Equal(PolicyContext.LoginBrowserPackage, plan.LoginBrowser.Package);
        // Moot in practice (Chrome is suspended outside Admin mode regardless), but the flag itself
        // should still track AdminModeActive rather than being unconditionally on or off.
        Assert.False(plan.LoginBrowser.BlockNonAllowlisted);
    }

    [Fact]
    public void LoginBrowser_BlocksNonAllowlistedUrls_WhileAdminModeIsActive()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: true));

        Assert.Equal(PolicyContext.LoginBrowserPackage, plan.LoginBrowser.Package);
        // The one window Chrome actually runs in is locked to the identity-provider hosts, so it
        // stays a sign-in surface rather than becoming free general browsing.
        Assert.True(plan.LoginBrowser.BlockNonAllowlisted);
    }

    [Fact]
    public void LoginBrowser_AllowsTheSignInSitesTheOwnerAdded()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: true, signInSites: ["examplebank.com"]));

        Assert.Contains("examplebank.com", plan.LoginBrowser.AllowedUrlPatterns);
        Assert.Contains("plaid.com", plan.LoginBrowser.AllowedUrlPatterns);
    }

    [Fact]
    public void LoginBrowser_WithNoSitesAdded_IsTheBuiltInList()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(adminModeActive: true));

        Assert.Equal(PolicyContext.LoginBrowserUrlAllowlist, plan.LoginBrowser.AllowedUrlPatterns);
    }

    [Fact]
    public void Plan_EnforcesAutoTimeAndTheFamilyFilterDns()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.True(plan.EnforceAutoTime);
        // CleanBrowsing family filter — the DNS half of the adult/social block.
        Assert.Equal("family-filter-dns.cleanbrowsing.org", plan.PrivateDnsHost);
    }

    [Fact]
    public void Plan_DisablesStatusBar_ToBlockTheSwipeDownShade()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.True(plan.DisableStatusBar);
    }

    [Fact]
    public void StatusBarDisable_SurvivesCutoverFinalization()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(finalized: true));

        Assert.True(plan.DisableStatusBar);
    }

    [Fact]
    public void Plan_GrantsHardRestrictedSmsAndCallLogToCommunicationApp()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.ReadSmsPermission),
            plan.PermissionGrants);
        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.ReadCallLogPermission),
            plan.PermissionGrants);
    }

    [Fact]
    public void Plan_GrantsWriteCallLogAndWriteContactsForDestructiveInboxWrites()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.WriteCallLogPermission),
            plan.PermissionGrants);
        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.WriteContactsPermission),
            plan.PermissionGrants);
    }

    // Post reads this phone's own number to leave it out of a group's members; Android
    // refuses the read without READ_PHONE_NUMBERS, even to the default SMS app.
    [Fact]
    public void Plan_GrantsReadPhoneNumbersSoGroupsLeaveThisPhoneOut()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.ReadPhoneNumbersPermission),
            plan.PermissionGrants);
    }

    // The owner's report (P14 B7): Post offers a note once a call ends, and the platform tells it a call ended only
    // through ACTION_PHONE_STATE_CHANGED, which it never delivers to an app without READ_PHONE_STATE. The call log was
    // granted on the locked phone and this was not, so the offer depended on a runtime dialog.
    [Fact]
    public void Plan_GrantsReadPhoneStateSoPostHearsACallEnd()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Equal("android.permission.READ_PHONE_STATE", PolicyContext.ReadPhoneStatePermission);
        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.ReadPhoneStatePermission),
            plan.PermissionGrants);
    }

    // Post's fallback when the Messages bridge is down is a plain text through the phone, and
    // Post no longer holds the texting role that used to carry SEND_SMS with it.
    [Fact]
    public void Plan_GrantsSendSmsSoPostCanStillTextWithTheBridgeDown()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.SendSmsPermission),
            plan.PermissionGrants);
    }

    [Fact]
    public void Plan_GrantsAreScopedToTheCommunicationApp()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext());

        Assert.All(plan.PermissionGrants,
            grant => Assert.Equal(PolicyContext.CommunicationPackage, grant.Package));
    }

    [Fact]
    public void Plan_GrantsSurviveCutoverFinalization()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(finalized: true));

        Assert.Contains(
            new PermissionGrant(PolicyContext.CommunicationPackage, PolicyContext.ReadSmsPermission),
            plan.PermissionGrants);
    }

    // ---- The owner's manual block is a true block for anything that is not Google's or the suite's ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnerBlockedThirdPartyApp_IsSuspended_SoPlayAndGeminiCannotOpenIt(bool adminModeActive)
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            blockedPackages: ["com.example.timewaster"], adminModeActive: adminModeActive));

        Assert.Contains("com.example.timewaster", plan.SuspendedPackages);
        Assert.DoesNotContain("com.example.timewaster", plan.RunnablePackages);
    }

    [Theory]
    [InlineData("com.google.android.apps.messaging")]
    [InlineData("com.google.android.apps.bard")]
    [InlineData("com.storyworthtelling.focusphone.audio")]
    [InlineData("com.storyworthtelling.pulp")]
    public void OwnerBlockedGoogleOrSuiteApp_StaysASoftBlock_StillRunningInTheBackground(string package)
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(blockedPackages: [package]));

        Assert.DoesNotContain(package, plan.SuspendedPackages);
    }

    [Theory]
    [InlineData("com.github.android")]
    [InlineData("com.remarkable.mobile")]
    public void OwnerBlockedAllowlistedThirdPartyApp_IsSuspendedDespiteTheAllowlist(string package)
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(blockedPackages: [package]));

        Assert.Contains(package, plan.SuspendedPackages);
        Assert.DoesNotContain(package, plan.RunnablePackages);
    }

    [Fact]
    public void AnAppThatIsNotBlocked_IsUnaffected()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(blockedPackages: ["com.example.timewaster"]));

        Assert.DoesNotContain("com.example.other", plan.SuspendedPackages);
        Assert.Contains(PolicyContext.GitHubPackage, plan.RunnablePackages);
    }

    [Fact]
    public void OwnerBlock_NeverSuspendsPlayStoreSettingsOrTheOwnersHeads()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(blockedPackages:
            [PolicyContext.PlayStorePackage, PolicyContext.SettingsPackage, PolicyContext.LauncherPackage]));

        Assert.DoesNotContain(PolicyContext.PlayStorePackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.SettingsPackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.LauncherPackage, plan.SuspendedPackages);
    }

    [Fact]
    public void OwnerBlock_NeverSuspendsTheRecentsProvider()
    {
        var plan = PolicyPlanBuilder.Build(DefaultContext(
            blockedPackages: ["com.example.recents"], systemRecentsPackage: "com.example.recents"));

        Assert.DoesNotContain("com.example.recents", plan.SuspendedPackages);
    }

    [Fact]
    public void WithNoBlockList_NothingExtraIsSuspended()
    {
        var withNone = PolicyPlanBuilder.Build(DefaultContext());
        var withEmpty = PolicyPlanBuilder.Build(DefaultContext(blockedPackages: []));

        Assert.Equal(withNone.SuspendedPackages.OrderBy(p => p), withEmpty.SuspendedPackages.OrderBy(p => p));
    }
}
