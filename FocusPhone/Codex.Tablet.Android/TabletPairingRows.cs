using Android.Views;
using Android.Widget;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Remarkable;
using Storyworthtelling.Voice.Health;

namespace Codex.Tablet;

/// <summary>
/// The reMarkable in Settings: how to pair, the code and the button, only while the pairing needs doing (never paired, or the
/// tablet turned it away). A working pairing isn't on the screen at all (owner's ruling, audit W8.4b).
/// </summary>
public static class TabletPairingRows
{
    /// <param name="paired">Draws the screen again once the pairing works.</param>
    /// <param name="gap">The space over the label, in pixels.</param>
    public static void AddTo(LinearLayout column, TabletPairing pairing, Action paired, int gap)
    {
        var host = column.Context!;
        // The pairing's health, not the token's presence, decides (audit 11 §11).
        var status = RemarkablePairingStatus.Describe(
            TabletPairing.IsPaired, HeadCredentialHealth.Store().Load().Get(RemarkableCredentialId.Value), "Not paired.");
        if (!status.NeedsPairing)
        {
            return;
        }

        var label = PaperUi.Label(host, "reMarkable");
        label.SetPadding(0, gap, 0, 0);
        column.AddView(label);
        if (TabletPairing.IsPaired)
        {
            column.AddView(PaperUi.Body(host, status.Line));
        }
        column.AddView(PaperUi.Secondary(host, "Open my.remarkable.com, choose to connect a device, and type the one-time code."));
        var code = PaperUi.MonoField(host, "one-time code");
        column.AddView(code);
        KeyConsoleLink.AddTo(column, SharedCredentialIds.Remarkable);
        var said = PaperUi.StatusLine(host, string.Empty);
        said.Visibility = ViewStates.Gone;
        column.AddView(PaperUi.SecondaryButton(host, status.Button, Pair));
        column.AddView(said);

        async void Pair()
        {
            var typed = code.Text?.Trim() ?? string.Empty;
            if (typed.Length == 0)
            {
                Say("Type the code from my.remarkable.com first.");
                return;
            }

            Say("Pairing…");
            try
            {
                await TabletPairing.Pair(typed);
                // So the other apps inherit it: one pairing serves all of them.
                await pairing.PublishToVault();
                paired();
            }
            catch (Exception e)
            {
                Say($"That code was refused: {PlainError.Describe(e, "reMarkable")}");
            }
        }

        void Say(string words)
        {
            said.Text = words;
            said.Visibility = ViewStates.Visible;
        }
    }
}
