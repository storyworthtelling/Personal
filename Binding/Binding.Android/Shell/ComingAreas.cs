using Android.Views;
using Android.Widget;
using Binding.Domain.Things;
using Codex.Domain.Design;
using Codex.Ui;
using Storyworthtelling.Materials;

namespace Binding.Shell;

/// <summary>The house map's tab. Until the map is drawn it says what Binding knows, and leads to the things.</summary>
public sealed class HouseArea(MainActivity host) : BindingArea(host)
{
    public override BinderArea Tab => new("House", TabGlyphs.House, PaperTheme.BindingMark, PaperTheme.BindingFill);

    public override View BuildView()
    {
        var book = BindingApplication.Things.Book;
        return EmptyPage.Build(Host, book.Entries.Count == 0
            ? "Your house will be drawn here. Start by finding what’s in it."
            : $"Your house will be drawn here. Binding knows {ThingWords.Count(book, BindingApplication.Things.Now)}.");
    }

    public override View BuildBottomBar() => BindingApplication.Things.Book.Entries.Count == 0
        ? PaperUi.BottomBar(Host, PaperUi.PrimaryButton(Host, "Find my things", Host.OpenFind))
        : PaperUi.BottomBar(Host, PaperUi.PrimaryButton(Host, "See your things", Host.OpenThings));
}

/// <summary>The routines' tab, empty until routines are built.</summary>
public sealed class RoutinesArea(MainActivity host) : BindingArea(host)
{
    public override BinderArea Tab => new("Routines", TabGlyphs.Checklist, PaperTheme.ProgressMark, PaperTheme.ProgressFill);

    public override View BuildView() => EmptyPage.Build(Host, "Your routines will be kept here. Google Home still runs them for now.");
}

internal static class EmptyPage
{
    public static View Build(MainActivity host, string words)
    {
        var page = new FrameLayout(host);
        var line = PaperUi.EmptyState(host, words);
        var edge = PaperTheme.Dp(host, DesignTokens.Space.X6);
        line.SetPadding(edge, edge, edge, edge);
        page.AddView(line, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
        return page;
    }
}
