using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Binding.Domain;
using Binding.Shell;
using Codex.Domain.Design;
using Codex.Ui;
using Codex.Ui.Voice;

namespace Binding;

/// <summary>
/// Binding's shell, and only the shell: the page with its header, the binder strip down the right edge and the bar under the page.
/// Each <see cref="BindingArea"/> owns what it shows. Its Java name is frozen, since the home screen's entry points at it.
/// </summary>
[Activity(
    Name = BindingIdentity.MainActivityName,
    Label = "Binding",
    MainLauncher = true,
    Exported = true,
    Theme = "@style/Theme.FocusPhone.Paper")]
[IntentFilter([Intent.ActionMain], Categories = [Intent.CategoryLauncher])]
public class MainActivity : Activity
{
    private BindingArea[] areas = [];
    private SettingsArea settings = null!;
    private int active;

    private LinearLayout headerSlot = null!;
    private FrameLayout content = null!;
    private FrameLayout barSlot = null!;
    private FrameLayout overlay = null!;
    private BinderTabs binder = null!;
    private string? shownTitle;

    /// <summary>The one Google sign-in, for the vault and the weekly logs.</summary>
    public VoiceGoogleAccount Account { get; } = new();

    private BindingArea Active => areas[active];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        settings = new SettingsArea(this);
        areas = [new HouseArea(this), new RoutinesArea(this), settings];
        foreach (var area in areas)
        {
            var which = area;
            area.Changed += () =>
            {
                if (Active == which)
                {
                    Render();
                }
            };
        }

        SetContentView(BuildLayout());
        CrashReporter.ShowPendingCrash(this);
    }

    public void OpenThings()
    {
        settings.OpenThings();
        TurnTo(settings);
    }

    public void OpenFind()
    {
        settings.OpenThings();
        settings.OpenFind();
        TurnTo(settings);
    }

    private void TurnTo(BindingArea area)
    {
        if (Active == area)
        {
            return;
        }

        Active.OnShown(false);
        active = Array.IndexOf(areas, area);
        binder.SetActive(active);
        Render();
        Active.OnShown(true);
    }

    private View BuildLayout()
    {
        var edge = PaperTheme.Dp(this, DesignTokens.Shape.ScreenEdgeDp);
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        headerSlot = new LinearLayout(this) { Orientation = Orientation.Vertical };
        headerSlot.SetPadding(edge, PaperTheme.Dp(this, DesignTokens.Space.X8), edge, 0);
        page.AddView(headerSlot);

        content = new FrameLayout(this);
        content.SetPadding(edge, 0, edge, 0);
        page.AddView(content, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        // Under the page and not the strip, which runs to the foot of the screen (owner's ruling, audit W8.3b).
        barSlot = new FrameLayout(this);
        page.AddView(barSlot);

        overlay = PaperUi.WrapForTopInset(this, page);
        foreach (var area in areas)
        {
            area.Overlay = overlay;
        }

        var spread = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        spread.AddView(overlay, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent) { Weight = 1 });

        binder = new BinderTabs(this);
        binder.SetAreas(areas.Select(area => area.Tab), active);
        binder.AreaSelected += index =>
        {
            if (index != active)
            {
                TurnTo(areas[index]);
                return;
            }

            // A tap on the tab already showing goes back to its first page.
            while (Active.GoBack())
            {
            }

            Render();
        };
        spread.AddView(binder, new LinearLayout.LayoutParams(PaperTheme.Dp(this, BinderTabs.WidthDp), ViewGroup.LayoutParams.MatchParent));
        return spread;
    }

    private void Render()
    {
        headerSlot.RemoveAllViews();
        if (Active.HeaderBack is { } back)
        {
            headerSlot.AddView(BackLink(back));
        }

        var header = PaperUi.ScreenHeader(this, Active.Title, Active.Tab.Hue);
        if (Active.HeaderLine is { } line)
        {
            header.SetPadding(0, 0, 0, 0);
            var words = PaperUi.StatusLine(this, line);
            words.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X2), 0, PaperTheme.Dp(this, DesignTokens.Space.X3));
            header.AddView(words);
        }

        headerSlot.AddView(header);

        // A list that fills in while it is read stays where the finger left it.
        var at = (content.GetChildAt(0) as ScrollView)?.ScrollY ?? 0;
        var samePage = shownTitle == Active.Title;
        content.RemoveAllViews();
        var view = Active.BuildView();
        shownTitle = Active.Title;
        content.AddView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        if (samePage && at > 0 && view is ScrollView scroll)
        {
            scroll.Post(() => scroll.ScrollTo(0, at));
        }

        barSlot.RemoveAllViews();
        if (Active.BuildBottomBar() is { } bar)
        {
            barSlot.AddView(bar);
        }
    }

    private View BackLink(string where)
    {
        var link = PaperUi.Label(this, $"‹ {where}");
        link.SetTextColor(PaperTheme.InkSoft);
        link.Gravity = GravityFlags.CenterVertical;
        link.SetMinimumHeight(PaperTheme.Dp(this, DesignTokens.Shape.TouchTargetDp));
        link.ContentDescription = $"Back to {where}";
        link.Clickable = true;
        link.Focusable = true;
        link.Click += (_, _) => OnBackPressed();
        return link;
    }

    protected override void OnResume()
    {
        base.OnResume();
        GoogleSignInHealth.ShowNotice(this, overlay);
        Render();
        Active.OnShown(true);
    }

    protected override void OnPause()
    {
        base.OnPause();
        Active.OnShown(false);
    }

    public override void OnBackPressed()
    {
        if (Active.GoBack())
        {
            Render();
            return;
        }

        base.OnBackPressed();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == VoiceGoogleAccount.RequestCode)
        {
            VoiceGoogleAccount.HandleChooserResult(resultCode, data);
        }
    }
}
