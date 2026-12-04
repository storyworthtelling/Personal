using Android.App;
using Android.Content;
using Android.OS;
using Android.Speech;
using Watch.Domain;
using Watch.Domain.Design;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

namespace Wave.Wear;

/// <summary>
/// Browse (P14 C4, W-6.1.6, A19; mock: Browse): Search by voice, playlists, artists, albums, genres and songs, then Up next and
/// the podcasts, read from the library the wrist holds (<see cref="WaveBrowse"/>, <see cref="WaveSearch"/> over
/// <see cref="HeldLibrary.Shelves"/>), so it opens at once and with the phone away. A song or an episode opens its choices:
/// Play, Play next and Add to the end, each one edit of the shared queue (<see cref="QueueEdits"/>) sent as the queue is. A
/// search is the system's dictation, matched here. Each page is handed only a name of the wrist's own for its step
/// (<see cref="WaveSession.Steps"/>), so nothing the owner browses goes to the system to keep. Opened from Now playing's title; its last row is Match your steps (<see cref="TempoActivity"/>, P14 C5).
/// </summary>
[Activity(Name = WatchIdentity.WaveBrowseName, Exported = false)]
public sealed class BrowseActivity : Activity
{
    private const string StepExtra = "step"; // not copy: an extra's name, holding the wrist's own name for a page
    private const int DictationRequest = 1;

    private WaveScreen screen = null!;
    private BrowseStep step = new(new BrowseTarget(BrowseKind.Home), []);
    private bool busy;

    public static Intent For(Context context) => new(context, typeof(BrowseActivity));

    /// <summary>Browse opened on one list (Up next's All shows).</summary>
    public static Intent For(Context context, BrowseTarget target) => For(context, new BrowseStep(target, []));

    private static Intent For(Context context, BrowseStep step)
    {
        var name = WaveSession.NewAct();
        WaveSession.Steps[name] = step;
        return new Intent(context, typeof(BrowseActivity)).PutExtra(StepExtra, name);
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (Intent?.GetStringExtra(StepExtra) is { } name && WaveSession.Steps.TryGetValue(name, out var held))
        {
            step = held;
        }
        var home = step.Target.Kind == BrowseKind.Home;
        screen = new WaveScreen(this, home ? WaveLayout.BrowseFirst : WaveLayout.ListTitleCentre);
        Draw();
    }

    protected override void OnDestroy()
    {
        if (IsFinishing && Intent?.GetStringExtra(StepExtra) is { } name)
        {
            WaveSession.Steps.TryRemove(name, out _);
        }
        base.OnDestroy();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != DictationRequest || resultCode != Result.Ok)
        {
            return;
        }
        var words = data?.GetStringArrayListExtra(RecognizerIntent.ExtraResults)?.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(words))
        {
            StartActivity(For(this, new BrowseStep(new BrowseTarget(BrowseKind.Search, words.Trim()), [])));
        }
    }

    private void Draw()
    {
        screen.Clear();
        var shelves = WaveSession.Library.Shelves;
        switch (step.Target.Kind)
        {
            case BrowseKind.Track or BrowseKind.Episode:
                DrawItem(shelves);
                return;
            case BrowseKind.Search:
                var found = WaveSearch.Find(shelves, step.Target.Key);
                screen.Heading(step.Target.Key);
                screen.Say(found.Count == 0 ? WaveWords.NothingFound : null);
                DrawRows(found, []);
                return;
        }

        var page = WaveBrowse.Open(shelves, step.Target);
        if (page.Heading.Length > 0)
        {
            screen.Heading(page.Heading);
        }
        screen.Say(WaveSession.Library.Edition(LibraryPart.Tracks) is null && WaveSession.Library.Edition(LibraryPart.Episodes) is null ? WaveWords.OpeningLibrary : page.Empty);
        DrawRows(page.Rows, page.Items);
    }

    private void DrawRows(IReadOnlyList<BrowseRow> rows, IReadOnlyList<string> list)
    {
        foreach (var row in rows)
        {
            var search = row.Target.Kind == BrowseKind.Search;
            var view = screen.Row(row.Label, row.Detail, search ? WatchWeight.Medium : WatchWeight.Regular);
            if (search && view.GetChildAt(0) is WatchTextView words)
            {
                // mock: Browse, "Search by voice" in Wave's colour of the hour.
                words.SetTextColor(WatchPaints.Of(WatchPaints.Glass(WatchApp.Wave, WatchPaints.Now())));
            }
            var target = row.Target;
            view.Click += (_, _) => Open(target, list);
        }
    }

    private void Open(BrowseTarget target, IReadOnlyList<string> list)
    {
        switch (target.Kind)
        {
            case BrowseKind.Search:
                Dictate();
                break;
            case BrowseKind.UpNext:
                StartActivity(UpNextActivity.For(this, Enum.Parse<WaveMedium>(target.Key)));
                break;
            case BrowseKind.Tempo:
                StartActivity(TempoActivity.For(this));
                break;
            default:
                StartActivity(For(this, new BrowseStep(target, list)));
                break;
        }
    }

    private void Dictate()
    {
        var dictation = new Intent(RecognizerIntent.ActionRecognizeSpeech)
            .PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm)
            .PutExtra(RecognizerIntent.ExtraPrompt, WaveWords.WhatToPlay)
            .PutExtra(RecognizerIntent.ExtraMaxResults, 1);
        if (dictation.ResolveActivity(PackageManager!) is null)
        {
            WaveLog.Warn("WAVE this watch has no dictation for a search");
            screen.Say(WaveWords.NoDictation);
            return;
        }
        StartActivityForResult(dictation, DictationRequest);
    }

    // ---- a song's or an episode's choices ----

    private void DrawItem(LibraryShelves shelves)
    {
        if (WaveBrowse.Item(shelves, step.Target.Key) is not { } item)
        {
            screen.Say(WaveWords.CantPlay);
            return;
        }
        screen.Heading(item.Title);
        screen.Say(null);
        foreach (var choice in item.Choices)
        {
            var view = screen.Row(WaveWords.For(choice), null, WatchWeight.Regular);
            view.Click += (_, _) => Choose(item, choice);
        }
    }

    private void Choose(ItemPage item, ItemChoice choice)
    {
        if (busy)
        {
            return;
        }
        var held = WaveSession.Playback.Queue(item.Medium);
        var now = DateTimeOffset.UtcNow;
        var change = choice switch
        {
            ItemChoice.Play when item.Medium == WaveMedium.Music => QueueEdits.PlayList(held, step.List.Count > 0 ? step.List : [item.Id], item.Id, WaveSide.Watch, now),
            ItemChoice.Play => QueueEdits.PlayNow(held, item.Id, WaveSide.Watch, now),
            ItemChoice.PlayNext => QueueEdits.PlayNext(held, item.Id, WaveQueueSend.Playing(item.Medium), WaveSide.Watch, now),
            _ => QueueEdits.AddToEnd(held, item.Id, WaveSide.Watch, now),
        };
        if (WaveWords.For(change.Refusal) is { } refused)
        {
            screen.Say(refused);
            return;
        }

        busy = true;
        var context = ApplicationContext!;
        var play = choice == ItemChoice.Play;
        var resume = change.Queue.Items.FirstOrDefault(entry => entry.Id == item.Id)?.Resume ?? TimeSpan.Zero;
        var start = new StartHere(item.Medium, item.Id, resume, true, PlaybackRate.Recorded);
        var working = Task.Run(async () =>
        {
            await WaveQueueSend.SendAsync(context, change.Queue);
            if (play)
            {
                WaveSession.Said = await WristStarter.StartAsync(context, start);
            }
        });
        working.ContinueWith(
            done =>
            {
                if (done.IsFaulted)
                {
                    WaveLog.Quiet("WAVE an edit from browse stopped", done.Exception!.GetBaseException());
                }
                RunOnUiThread(() =>
                {
                    busy = false;
                    if (IsFinishing || IsDestroyed)
                    {
                        return;
                    }
                    if (play)
                    {
                        // Success is the screen changing (WD §6): back to Now playing, where it plays.
                        StartActivity(new Intent(this, typeof(NowPlayingActivity)).AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop));
                    }
                    Finish();
                });
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }
}
