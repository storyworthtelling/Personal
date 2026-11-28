using Android.App;
using Android.Views;
using Codex.Ui;
using Constitution.Domain.Today;
using Constitution.MealsTab;

namespace Constitution.Today;

/// <summary>
/// Today's pinned bottom bar: "I ate something else" (C-4.1.4, book p.11), which opens the one camera of <see cref="AteSomethingElseFlow"/>,
/// and Deliver now, which runs what the delivery schedule runs, once. The primary goes last on the right (BarOrder). Each button is drawn
/// disabled while its own work is in flight. This file is the only one in Today allowed a listener.
/// </summary>
public static class TodayActionBar
{
    public static View Build(Activity host, AteSomethingElseFlow? flow, Action deliverNow, bool delivering)
    {
        var ate = PaperUi.SecondaryButton(host, TodayModel.ActionLabel, () => flow?.Start());
        ate.Enabled = flow is { CanStart: true };

        var deliver = PaperUi.PrimaryButton(host, DeliverNowWords.Label, deliverNow);
        deliver.Enabled = !delivering;
        return PaperUi.BottomBar(host, ate, deliver);
    }
}
