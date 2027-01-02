using Android.Content;
using Android.Net.Wifi;
using Android.Views;
using Android.Widget;
using Binding.Domain.Diagnostics;
using Binding.Domain.Things;
using Codex.Domain.Design;
using Codex.Ui;
using Storyworthtelling.Things;

namespace Binding.Things;

/// <summary>Find my things (the approved screen 3): one note for each maker, filling in as its things are heard on the Wi-Fi.</summary>
public sealed class FindPage(MainActivity host, FrameLayout overlay, Action redraw, Action seeAll, Action signIn) : ThingPage(host, overlay, redraw)
{
    private readonly List<FoundThing> found = [];
    private CancellationTokenSource? looking;
    private string? problem;

    public override string Title => "Find my things";

    public override string Line => FindWords.Header(found.Count, looking is not null);

    public override void Show()
    {
        if (looking is null && found.Count == 0)
        {
            Look();
        }
    }

    public override void Hide()
    {
        looking?.Cancel();
        looking = null;
    }

    public override View BuildView()
    {
        var column = Column(Host, out var scroll);
        if (problem is not null)
        {
            column.AddView(PaperUi.ProblemLine(Host, problem));
        }

        var place = 0;
        foreach (var maker in FindWords.Makers(found, BindingApplication.SmartLife.SignedIn))
        {
            ThingNote.AddTo(column, ThingNote.Build(Host, maker.Kind, maker.Name, maker.Line, place++,
                mark: maker.Act is null ? "Found" : null, act: maker.Act is null ? null : (maker.Act, signIn)));
        }

        if (looking is null && found.Any(one => one is { Road: ThingRoad.Tuya, Kind: ThingKind.Other })
            && BindingApplication.SmartLife is { SignedIn: true, LastAsk: { } last } && SmartLifeWords.Problem(last) is { } why)
        {
            column.AddView(PaperUi.ProblemLine(Host, why));
        }

        var note = PaperUi.Secondary(Host,
            "WiZ lights and plugs are found here now. If one is missing, open the WiZ app and turn on Allow local communication, under Settings, then Security.");
        note.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X4), 0, 0);
        column.AddView(note);
        return scroll;
    }

    public override View BuildBottomBar()
    {
        var all = PaperUi.PrimaryButton(Host, "See your things", seeAll);
        if (looking is not null)
        {
            return PaperUi.BottomBar(Host, all);
        }

        return PaperUi.BottomBar(Host, PaperUi.SecondaryButton(Host, "Look again", Look), all);
    }

    private async void Look()
    {
        using var mine = looking = new CancellationTokenSource();
        found.Clear();
        problem = null;
        Redraw();
        var watched = TapWatch.Action(BindingKeyActions.Find, Infrastructure.Things.ThingDesk.LookFor + TimeSpan.FromMinutes(1));
        var ears = (Host.ApplicationContext?.GetSystemService(Context.WifiService) as WifiManager)?.CreateMulticastLock("binding-find");
        try
        {
            ears?.Acquire();
            var stop = mine.Token;
            await Task.Run(() => BindingApplication.Things.FindAsync(one => Host.RunOnUiThread(() =>
            {
                if (ReferenceEquals(looking, mine))
                {
                    // Heard again with its key, it takes the place of what was heard first.
                    found.RemoveAll(before => before.Road == one.Road && before.Id == one.Id);
                    found.Add(one);
                    Redraw();
                }
            }), stop));
            watched.Succeeded();
        }
        catch (OperationCanceledException)
        {
            watched.Succeeded();
        }
        catch (Exception e)
        {
            watched.Failed(e.GetType().Name);
            HeadLog.Warn(BindingApplication.ThingsTag, "Looking stopped", e);
            problem = Storyworthtelling.Diagnostics.PlainError.Describe(e, "Your Wi-Fi");
        }
        finally
        {
            if (ears?.IsHeld == true)
            {
                ears.Release();
            }

            if (ReferenceEquals(looking, mine))
            {
                looking = null;
                Redraw();
            }
        }
    }
}
