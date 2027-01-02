using Android.Views;
using Android.Widget;
using Binding.Domain.Diagnostics;
using Binding.Domain.Things;
using Codex.Domain.Design;
using Codex.Ui;
using Storyworthtelling.Things;

namespace Binding.Things;

/// <summary>
/// Everything Binding knows, the worst first (the approved screen 4). Opening it asks each thing how it is, so the page is true now
/// rather than when something was last used.
/// </summary>
public sealed class ThingsPage(MainActivity host, FrameLayout overlay, Action redraw, Action find, Action<string> mend) : ThingPage(host, overlay, redraw)
{
    private static readonly TimeSpan ActWithin = TimeSpan.FromSeconds(20);

    private CancellationTokenSource? asking;
    private bool busy;
    private string? problem;

    public override string Title => "Things";

    public override string Line
    {
        get
        {
            var desk = BindingApplication.Things;
            return busy ? $"{ThingWords.Count(desk.Book, desk.Now)}. Asking each one." : ThingWords.Count(desk.Book, desk.Now);
        }
    }

    public override async void Show()
    {
        if (asking is not null || BindingApplication.Things.Book.Entries.Count == 0)
        {
            return;
        }

        using var mine = asking = new CancellationTokenSource();
        busy = true;
        Redraw();
        try
        {
            var stop = mine.Token;
            await Task.Run(() => BindingApplication.Things.AskAllAsync(stop));
        }
        catch (OperationCanceledException)
        {
            // the page was left
        }
        catch (Exception e)
        {
            HeadLog.Warn(BindingApplication.ThingsTag, "The things couldn’t be asked", e);
        }
        finally
        {
            if (ReferenceEquals(asking, mine))
            {
                asking = null;
                busy = false;
                Redraw();
            }
        }
    }

    public override void Hide()
    {
        asking?.Cancel();
        asking = null;
        busy = false;
    }

    public override View BuildView()
    {
        var desk = BindingApplication.Things;
        var column = Column(Host, out var scroll);
        if (problem is not null)
        {
            column.AddView(PaperUi.ProblemLine(Host, problem));
        }

        if (desk.Book.Entries.Count == 0)
        {
            column.AddView(PaperUi.EmptyState(Host, "Nothing here yet. Look for what’s on your Wi-Fi."));
        }

        var place = 0;
        foreach (var section in ThingWords.Sections(desk.Book, desk.Now))
        {
            var heading = PaperUi.Heading(Host, section.Title);
            heading.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X3), 0, PaperTheme.Dp(Host, DesignTokens.Space.X1));
            column.AddView(heading);
            foreach (var entry in section.Entries)
            {
                var key = entry.Thing.Key;
                var broken = entry.Health(desk.Now) == ThingHealth.NotAnswering;
                ThingNote.AddTo(column, ThingNote.Build(
                    Host, entry.Thing.Kind, entry.Thing.Name, ThingWords.Line(entry, desk.Now, TimeZoneInfo.Local), place++,
                    problem: broken, act: broken ? ("Mend", () => mend(key)) : null, open: () => OpenCard(key)));
            }
        }

        return scroll;
    }

    public override View BuildBottomBar() => PaperUi.BottomBar(Host, PaperUi.PrimaryButton(Host, "Add something new", find));

    private void OpenCard(string key)
    {
        if (BindingApplication.Things.Book.For(key) is not { } entry)
        {
            return;
        }

        var acts = new List<CardAction>();
        if (entry.Thing.Switches)
        {
            acts.Add(new CardAction("Blink it", () => Act(key, desk => desk.BlinkAsync(key, CancellationToken.None)), Lead: true,
                Detail: "To see which one it is. It ends as it was."));
            acts.Add(new CardAction("Turn it on", () => Act(key, desk => Turn(desk, key, true))));
            acts.Add(new CardAction("Turn it off", () => Act(key, desk => Turn(desk, key, false))));
        }

        acts.Add(new CardAction("Name it", () => Name(entry)));
        acts.Add(new CardAction("Mend it", () => mend(key)));
        acts.Add(new CardAction("Take it off the list", () => TakeOff(key), Detail: "Looking for your things again brings it back."));
        ActionCard.Show(Host, Overlay, entry.Thing.Name, ThingWords.Kind(entry.Thing.Kind), [.. acts]);
    }

    private static async Task<bool> Turn(Infrastructure.Things.ThingDesk desk, string key, bool on) =>
        await desk.AskAsync(key, new ThingChange(On: on), CancellationToken.None) is { Answered: true };

    private async void Act(string key, Func<Infrastructure.Things.ThingDesk, Task<bool>> act)
    {
        var watched = TapWatch.Action(BindingKeyActions.Switch, ActWithin);
        try
        {
            var done = await Task.Run(() => act(BindingApplication.Things));
            problem = done ? null : $"{BindingApplication.Things.Book.For(key)?.Thing.Name ?? "It"} didn’t answer.";
            watched.Succeeded();
        }
        catch (Exception e)
        {
            watched.Failed(e.GetType().Name);
            problem = Storyworthtelling.Diagnostics.PlainError.Describe(e, "Your Wi-Fi");
        }

        Redraw();
    }

    private void Name(ThingEntry entry) => ActionCard.AskText(
        Host, Overlay, "Name it", "What you’d say to Google.", "Sofa lamp", entry.Thing.Name, "Keep", said =>
        {
            if (said.Trim().Length == 0)
            {
                return "It needs a name.";
            }

            BindingApplication.Things.Change(book => book.Named(entry.Thing.Key, said));
            Redraw();
            return null;
        });

    private void TakeOff(string key)
    {
        var desk = BindingApplication.Things;
        var entries = desk.Book.Entries.ToList();
        var at = entries.FindIndex(entry => entry.Thing.Key == key);
        if (at < 0)
        {
            return;
        }

        desk.Change(book => book.Without(key));
        Redraw();
        DogEar.Show(Host, Overlay, $"{entries[at].Thing.Name} taken off.", () =>
        {
            desk.Change(book => book.PutBack(entries[at], at));
            Redraw();
        });
    }
}
