# P14 · Watch — on-device test plan (W-10.1.1)

The owner runs this with both watches and both phones (W-10.1.2). Every check here exists because the tests proved it only
against fakes: "passes against fakes" is not "works" (plan §0.3, §8). Each check brings back **a plain observation, a word
from a log line or a count**, never an impression and never a value.

`Watch.Tests/Guard/DeviceTestPlanCoversPlanTests` reads this file. It fails if a PBI that `P14-PLAN.md` flags **Device** has no
check naming it on the check's own line, if a chunk or fix round in `P14-PROGRESS.md` that leaves something for a device is not
named in the coverage table below, or if a constant the progress file records as chosen and not measured is missing from group K.

## How to use this document

- **Write results in your own copy in Drive, not in the repository.** The repository copy stays blank and uses invented data only
  (Sam, Lee, Robin, Juniper, `example.com`, `555-01xx` numbers, invented songs, shows and workouts). Never write a real message,
  name, number, reading, token, login or the vault passphrase into any copy that is committed.
- Each check has **Steps**, **Pass** (what passing looks like) and **Record** (what to bring back). Some have **Needs**.
- Run the groups in order; later groups assume earlier ones passed. Mark each check P (pass), F (fail) or S (skipped, with the
  reason).
- **A failure reopens its PBI.** Report it by check id and PBI (for example `E7`, W-5.1.9); that PBI goes back to "reopened" in
  `Watch/P14-PROGRESS.md` with the check id, and the fix comes back through a chunk like any other.
- Log lines are the evidence. On a watch: `adb logcat -d -s Point Dash Wave Beat` (the logcat tags in code: `Point` is the installer, whose lines begin `UPDATE`; `Dash`,
  `Wave` and `Beat` are the apps). On Phone O the watch's Beat lines from Constitution's listener are tagged `Beat` too. On a phone:
  the app's Diagnostics export, or the weekly log loop. Both carry outcome words and counts only; quote those, nothing else.

## Devices and roles

| Name | What | Role |
|---|---|---|
| Watch O | the owner's Pixel Watch 2 (LTE, Fi, shared number) | Point, the installer, Dash, Wave, Beat |
| Watch P | the partner's newer Pixel Watch | Wave and Beat only, installed by hand (A39) |
| Phone O | the owner's locked phone (Flyleaf as device owner) | Flyleaf, Post, Score, Constitution |
| Phone P | the partner's unrestricted phone | Score and Constitution |
| Tablet O, Tablet P | the two reMarkables | the Saturday digest |

Record each watch's Wear OS version and case size (41 mm or 45 mm) in A2. Where a check says "both sizes" and only one size is
on hand, mark the other size S with that reason.

## Group index

| Group | What | Checks |
|---|---|---|
| A | Setup: the owner's actions (plan §7) | A1 to A7 |
| B | The first `build-watch.yml` run on `main` | B1 to B5 |
| C | Point, the face | C1 to C6 |
| D | The installer and updates from Flyleaf | D1 to D9 |
| E | Dash | E1 to E17 |
| F | Wave | F1 to F17 |
| G | Beat | G1 to G20 |
| H | Body: the watch's day through Fitbit | H1 to H3 |
| I | Her watch | I1 to I6 |
| J | The weekly log loop reading the watch lines | J1 to J4 |
| K | Constants nobody has evidence for | K1 to K15 |
| L | Battery over a real day | L1 to L2 |

## Coverage: what each chunk left for a device

| Progress section | Its device items are checked in |
|---|---|
| Chunk A2 (the kit and haptics) | E7, E15, F2, F3, F15, G2 |
| Chunk A3 (the face) | C1 to C6 |
| Chunk A4 (the form rule) | D1, D2, D9 |
| Chunk A5 (the installer) | D3 to D7 |
| Chunk A6 (Flyleaf sends) | D3, D4, D8 |
| Chunk A7 (the workflow) | B1 to B5 |
| Release A fix round | B3, B4, D6, D7 |
| Chunk B1, Chunk B2 (Post's relay and listener) | E1, E2, E3 |
| Chunk B3 (tokens) | F1 |
| Chunk B4 (People waiting, a reply) | E1, E2, E4, E15, E16 |
| Chunk B5 (filing, deleting, photos) | E5, E6 |
| Chunk B6 (the Rolodex) | E8 |
| Chunk B7 (the call note, mail) | E10, E11 |
| Chunk B8 (the tile, the buzz, call screening) | A4, E7, E9, E12, E13, E14 |
| Release B fix round | E5, E10, E12, E17 |
| Chunk C1 (sign-in routes) | F1 |
| Chunk C2 (Score's side) | F5, F6, F7, F8 |
| Chunk C3 (Now playing, streaming) | F2, F3, F4, F16 |
| Chunk C4 (browse, podcasts, edits, the log relay) | F9, F10, F11, F17 |
| Chunk C5 (the tile, cadence tempo) | F12, F13, F14 |
| Release C fix round | F4, F6, F7, F12 |
| Chunk D1 (contracts, Ease off's rule) | G8, G9, K1 |
| Chunk D2 (Constitution's side) | G1, G14, G15, G16 |
| Chunk D3 (Beat on the watch) | G2 to G7, G12, G13 |
| Chunk D4 (readings, the beat to Wave) | G4, G8, G9, G17 |
| Chunk D5 (the digest) | G18 |
| Release D fix round | G5, G6, G11, G12, G13, G15 |
| Chunk E1 (the day through Health Connect) | H1, H2, H3 |
| Chunk E2 (the eating-out card) | G19 |
| Chunk E3 (her watch) | I1 to I6 |
| Release E fix round | G19, G20 |
| Chunk F1 (this plan; the run is W-10.1.2) | A1 |
| Release F fix round (the review of this plan) | D4, D6, D7, D9, E17, G17, G19, H1, K1, K13 to K15 |

---

## Group A — Setup (plan §7)

**A1 · Your copy, and the run itself** (W-10.1.2)
- Steps: copy this document into your Drive. Note the date, the four devices and the build numbers (each Settings foot line on
  the phones; `adb shell dumpsys package <package> | grep versionCode` on a watch).
- Pass: a copy exists outside the repository, and every later check's Record line is filled in there.
- Record: the builds under test.

**A2 · The watches as they are** (W-10.1.2, W-2.1.1)
- Steps: on each watch, Settings → System → About: Wear OS version and model; note the case size.
- Pass: both recorded.
- Record: version and size per watch.

**A3 · The installer, once by hand** (W-3.1.2)
- Needs: B2 passed (a signed installer on `watch-latest`).
- Steps: on Watch O, Developer options → ADB debugging and Wireless debugging; `adb pair`, `adb connect`; `adb install` the Point
  installer's `.watch.apk` from `watch-latest`. Then `adb shell am start` nothing: the installer has no screen.
- Pass: the install succeeds; within the next Flyleaf run (D3) the watch's apps arrive. If they do not, try once starting a
  component (the stopped state, Chunk A5), and record whether that was needed.
- Record: installed (yes/no); whether a start was needed.

**A4 · The watch's own settings** (W-5.1.9, W-1.3.1)
- Steps, Watch O: Bedtime mode or Do Not Disturb on your schedule, letting through calls from starred contacts and repeat
  callers (on the watch, or on Phone O with Do Not Disturb synced). In the Pixel Watch app on Phone O, turn off Google Messages'
  notifications on the watch. Add the People waiting and Now playing tiles. Check that Phone O's starred contacts (invent one for
  testing: Robin) show as starred on the watch.
- Pass: each setting is where it should be.
- Record: which of these the watch let you set itself, and which only the phone could.

**A5 · Do Not Disturb access for Beat** (W-7.1.3)
- Steps: `adb shell cmd notification allow_dnd com.storyworthtelling.constitution` on Watch O (or Settings → Apps → Special app
  access → Do Not Disturb access, if it exists). Set Do Not Disturb's priority to let calls through.
- Pass: the command succeeds or the screen exists.
- Record: which route worked.

**A6 · Old tags and TIDAL** (W-6.1.5, W-9.2.1)
- Steps: delete the old `watch-spike` pre-release and tag on GitHub. Confirm the household's TIDAL plan and that the partner has
  her own login (A22). RCS is off for the number (A16).
- Pass: done.
- Record: done (yes/no).

**A7 · Health Connect writes for Constitution** (W-8.1.1)
- Steps: on Phone O, open Constitution after Beat's first kept session (G14); answer its ask for the four writes (exercise,
  heart rate, distance, steps). If no ask appears, grant them in Health Connect's own screen.
- Pass: the ask appears once, and after it the waiting sessions are written (G15).
- Record: ask seen (yes/no).

## Group B — The first `build-watch.yml` run on `main`

**B1 · The run goes green** (W-3.2.1, W-3.1.2)
- Steps: after the release's merge, open Actions → "Build watch APKs" on `main`.
- Pass: every step green: the tests, every head in `WATCH_HEADS`, the face, signing, and the DEPENDENCY, APP ID, FORM, ABI, ICON
  and FONT checks.
- Record: the run's result and, if red, the first failing step's name.

**B2 · `watch-latest` holds the watch APKs** (W-3.1.1, W-3.1.2)
- Steps: open the `watch-latest` release.
- Pass: each watch app is there as `<name>.watch.apk` with a `.json` sidecar saying `form: watch`; nothing named `.watch.apk` is
  on `apps-latest`.
- Record: the asset list's names.

**B3 · `releases/latest` is still the phones'** (W-3.1.1)
- Steps: `gh api repos/{owner}/{repo}/releases/latest --jq .tag_name`.
- Pass: it prints `apps-latest`.
- Record: the printed tag.

**B4 · One signature, and 32-bit arm** (W-3.1.2, W-3.1.3)
- Steps: `apksigner verify --print-certs` on the installer's APK and on Flyleaf's; `unzip -l` a watch APK.
- Pass: the same certificate digest on both; `lib/armeabi-v7a/` beside `lib/arm64-v8a/`.
- Record: same (yes/no); both ABIs (yes/no).

**B5 · The face's preview passes on the runner** (W-2.1.1)
- Steps: the run's FaceStudio test step.
- Pass: `TheCommittedFaceIsCurrent` passes, and the run leaves no diff in `Watch/Point.Face`.
- Record: pass/fail.

## Group C — Point, the face

**C1 · The face installs and is chosen** (W-2.1.1)
- Steps: on each watch, long-press the face and choose Point from the picker.
- Pass: the picker shows the preview; the face draws (not black). If black, `adb logcat -d` as it is chosen and keep the renderer's
  error line's words.
- Record: draws (yes/no) per watch.

**C2 · The hour as a shape, the minute as a colour** (W-2.1.1)
- Steps: watch the face across an hour boundary, and at 1, 2 and 4 o'clock if the day allows (or set the time by hand).
- Pass: 1 is a dot, 2 a line, 4 a diamond standing on its point; the colour moves with the minute; an afternoon hour has its
  second ring.
- Record: each seen (yes/no).

**C3 · The date** (W-2.1.1)
- Steps: look at the date line.
- Pass: weekday and day in Plex Mono, in the shape's colour at low saturation; nothing else on the face.
- Record: as drawn (yes/no).

**C4 · Always-on** (W-2.1.1)
- Steps: let the watch dim.
- Pass: the shape in outline only, no date, and the shape still clipped to its polygon.
- Record: as drawn (yes/no).

**C5 · Both sizes** (W-2.1.1)
- Steps: C1 to C4 on a 41 mm and a 45 mm watch.
- Pass: nothing clipped or crowded on either.
- Record: per size.

**C6 · No taps on the face** (W-2.1.2)
- Steps: tap the shape, the date and the edges.
- Pass: nothing happens beyond the system's own gestures; tiles and the crown are the way in.
- Record: pass/fail.

## Group D — The installer and updates from Flyleaf

**D1 · The phone never installs a watch APK** (W-3.1.1)
- Steps: on Phone O, Flyleaf's Settings → Install from GitHub now. Then try Install APK from Downloads… with a `.watch.apk`.
- Pass: Post, Score and Constitution keep their phone builds; the Downloads install is refused with a sentence; the update line says
  how it went.
- Record: the update line's words; refused (yes/no).

**D2 · Score on Phone P never installs Wave** (W-3.1.1)
- Steps: on Phone P, let Score's own update run (or start it from Settings).
- Pass: Score stays Score; its log says it passed over the watch asset.
- Record: pass/fail.

**D3 · The first install asks once on the wrist** (W-3.1.2, W-3.1.3)
- Needs: A3.
- Steps: on Phone O, Install from GitHub now, with Watch O near. Watch the wrist.
- Pass: for each watch app not yet installed, one card on the watch; tapping it opens the system's prompt; after it, the app is
  installed. Flyleaf's Settings line says how the watch's run went.
- Record: cards seen (count); installed (count); the line's words.

**D4 · An update needs no tap** (W-3.1.2, W-3.1.3)
- Steps: after a newer `main` build of a watch app, wait for the six-hourly run (or tap Install from GitHub now).
- Pass: the watch app updates with no card (`USER_ACTION_NOT_REQUIRED`). If a card appears, that is risk R2: record it; the update
  still lands after one tap.
- Record: tap needed (yes/no) per app; the `UPDATE` lines' outcome words (`adb logcat -d -s Point`).

**D5 · Over the cloud relay** (W-3.1.3)
- Steps: repeat D4 with Watch O on Wi-Fi or LTE and Phone O out of Bluetooth range.
- Pass: the update arrives; Flyleaf's run stays inside its ten minutes.
- Record: arrived (yes/no); Flyleaf's run line.

**D6 · A swiped-away card is offered again** (W-3.1.2)
- Steps: when a first-install card appears, swipe it away without answering. Wait for the next run, or three days for the
  platform to let the session go.
- Pass: the build is offered again (tag `Point`: `UPDATE <package> <version>: the platform let the waiting prompt go, so it’s offered
  again`), and no decline was recorded.
- Record: offered again (yes/no); days waited.

**D7 · A session the installer abandoned is ignored** (W-3.1.2)
- Steps: while a card waits, publish a newer build and let it arrive.
- Pass: one card, for the newer build; the installer's log (`adb logcat -d -s Point`) has `UPDATE <package> <version>: a status for a
  session this installer abandoned, ignored`; no decline.
- Record: pass/fail.

**D8 · The installed versions come back** (W-3.1.3)
- Steps: after D3 or D4, open Flyleaf's Settings.
- Pass: the watch's line names the run's outcome without a delay of more than a minute after the install.
- Record: the line's words.

**D9 · The form read from the APK** (W-3.1.1, W-3.1.2)
- Steps: after an install, `adb logcat -d -s Point` and read the `UPDATE` lines.
- Pass: no refusal for a form disagreement on any watch APK (the manifest's two readings agree on the device).
- Record: refusals (count).

## Group E — Dash

**E1 · People waiting with the phone near** (W-4.1.1, W-5.1.1)
- Needs: Phone O on, in Bluetooth range; two invented correspondences waiting in Post (texts from Robin and Juniper).
- Steps: open Dash.
- Pass: both names, newest first, one line each, relative time, no count and no unread mark; the same order as Post's Mailbox.
- Record: matches the Mailbox (yes/no); seconds to show.

**E2 · People waiting with the phone at home** (W-4.1.1)
- Steps: leave Phone O at home on Wi-Fi; take Watch O out on LTE. Send it a text from another phone (invented: Lee). Open Dash.
- Pass: Lee appears; nothing missing that Post holds; a quiet line, no buzz, if the relay is slow (risk R3).
- Record: seconds to appear; any line shown.

**E3 · A conversation, and read on the wrist is read on the phone** (W-4.1.1, W-5.1.1)
- Steps: open Robin's conversation on the watch; then open Post.
- Pass: the last messages as Post shows them; Robin is read on Phone O too.
- Record: pass/fail.

**E4 · A reply by dictation and by keyboard** (W-5.1.2, W-4.1.1)
- Steps: reply to Robin by voice ("See you at six"), then by the system's input screen.
- Pass: both arrive on Robin's phone once each, through Post's send path; Post's Mailbox shows them sent.
- Record: arrived (count); duplicates (count).

**E5 · Filing and deleting, undo-first** (W-5.1.4, W-4.1.1)
- Steps: long-press Juniper; File. Before the ring closes, Undo. Then Delete and let the ring close.
- Pass: the undo takes it back on the phone and the wrist says so only after Post has; the delete lands once the ring closes; Post's
  tombstone holds (it does not come back on the next sync). The ring lasts six seconds or Android's "Time to take action".
- Record: each pass/fail; ring length in seconds.

**E6 · A group text and a photo** (W-5.1.3)
- Steps: from an invented group (Robin, Lee, Juniper) send a text and a photo to the owner. Open it on the watch; reply.
- Pass: one thread; the photo shown cropped, not stretched; the reply reaches everyone as one group message.
- Record: pass/fail; photo seconds to show.

**E7 · The text buzz** (W-1.3.1, W-5.1.9)
- Steps: during the day, have Robin text the owner. Then a mail arrives (invented, from `sam@example.com`).
- Pass: the text is two short taps; the mail is silent; no Google Messages buzz beside Dash's (A4's setting). If Post's own card
  also buzzes the watch, note it: the owner chooses between the card and the double buzz.
- Record: buzzes felt per event.

**E8 · A new text from the Rolodex** (W-5.1.2)
- Steps: People waiting → New text; search "Jun" by voice and by keyboard; pick Juniper; send.
- Pass: the list finds Juniper as the crown scrolls; the text reaches Juniper's number, which the watch never showed.
- Record: pass/fail; seconds for the list to fill.

**E9 · Overnight** (W-5.1.9, W-1.3.1)
- Needs: A4. During the owner's Bedtime hours.
- Steps: Robin (starred) texts and calls; Juniper (not starred) texts and calls; Juniper calls again within fifteen minutes.
- Pass: Robin's text buzzes as a request to talk and Robin's call rings; Juniper's first text and call are quiet; Juniper's second
  call rings.
- Record: each pass/fail.

**E10 · The call note** (W-5.1.5)
- Steps: take a call from Robin on the watch with Phone O near, then one on LTE with Phone O at home. Hang up; come back to Dash.
- Pass: Dash offers a note for each call; a dictated note reaches Post's call note; after a watch restart in between, the offer is
  still there.
- Record: offered (yes/no) per route; the note landed (yes/no).

**E11 · Mail lines** (W-5.1.6)
- Steps: Dash → Mail, with mail waiting from an invented person and a newsletter.
- Pass: the person's subject, sender and time; the newsletter not shown; no buzz.
- Record: pass/fail.

**E12 · Call screening** (W-5.1.9)
- Needs: A4; allow Dash's call screening when People waiting asks (or Settings → Apps → Default apps → Caller ID and spam).
- Steps: from a number not in the watch's contacts (invented: 555-0142) call once, then again within fifteen minutes, then once more
  after twenty minutes.
- Pass: the first call shows without ringing; the second rings; the third shows without ringing. If Wear OS offers no role,
  nothing is asked and unknown numbers ring: record that.
- Record: role offered (yes/no); each call's result.

**E13 · The People waiting tile** (W-5.1.7)
- Steps: swipe to the tile with two waiting; tap it.
- Pass: the dash glyph, the newest name in full, no count; it refreshes within ten minutes of a new text; a tap opens People
  waiting.
- Record: pass/fail; minutes to refresh.

**E14 · A number never shows as a name** (W-4.1.1, W-5.1.1)
- Steps: a text from a number not in the phone's book.
- Pass: it shows as "Unknown number"; no digits on the wrist.
- Record: pass/fail.

**E15 · TalkBack** (W-5.1.1, W-5.1.2)
- Steps: turn on TalkBack; go through People waiting, a conversation, Reply, the act screen and the tile.
- Pass: every row, bubble and button is read by its words; Undo is reachable.
- Record: anything not read.

**E16 · Layouts on both sizes** (W-5.1.1, W-5.1.7)
- Steps: E1, E3, E5, E8, E13 on a 41 mm and a 45 mm watch.
- Pass: nothing clipped; text wraps once at most and never shrinks.
- Record: per size.

**E17 · A contact kept only on the phone rings first time** (W-5.1.9)
- Needs: E12's call screening on. An invented contact (Lee) saved on Phone O only, in an account the watch does not read, if one exists;
  otherwise any contact, and note that.
- Steps: check the phone's contacts are on the watch (Settings → Accounts, or the watch's Contacts app); then Lee calls the watch once.
- Pass: Lee's first call rings. If it is silenced as unknown, the contact is not on the watch: the fix is the account's contact sync,
  and the check is recorded F with that reason (Release B fix round).
- Record: rang first time (yes/no); where the contact was saved.

## Group F — Wave

**F1 · The sign-in routes** (W-6.1.2, W-4.1.2)
- Steps: follow `P14-PROGRESS.md` "How the owner runs the sign-in check on the watch" on Watch O. Then `adb logcat -d -s Wave`.
- Pass: the `KEYS probe …` lines say which step answered (`Issued`, `ConsentShown`, `Refused …`), and the verdict is `FromWatch`
  or `FromPhone`, not `Neither`. Later, in normal use, `KEYS route …` lines appear once per process, then at 10 and 100.
- Record: the verdict word; consent screens seen (count); the route lines' words.

**F2 · Now playing** (W-6.1.1)
- Steps: open Wave with music playing on the watch, then paused.
- Pass: the wave bright as far as it played, its height the volume, flat when paused; three lines as the mockup; a tap pauses and
  plays, edge taps skip; the crown changes volume with the ghost of the old height.
- Record: pass/fail each.

**F3 · The glow and motion on a real screen** (W-6.1.1)
- Steps: watch the wave for a track change and a pause.
- Pass: drawn as the mockup, without tearing.
- Record: pass/fail.

**F4 · Drive streaming over LTE** (W-6.1.2)
- Needs: F1. Phone O at home; Watch O on LTE with earbuds.
- Steps: play a Drive album for thirty minutes on a walk.
- Pass: no gap between tracks (the look-ahead); a pause and a rebuffer kept apart (a rebuffer leaves the resume point alone);
  after a 401, a fresh token and the track goes on.
- Record: gaps (count); stops (count); minutes played.

**F5 · Who plays, and moving it** (W-6.1.4)
- Steps: start a queue on Phone O in Score; on the watch, "Move here". Then start on the watch and move it to the phone.
- Pass: one line says where it plays; the move picks up at the same point within a few seconds.
- Record: seconds per move; the point kept (yes/no).

**F6 · The remote, either way** (W-6.1.4)
- Steps: with music on Phone O and Score closed, pause, skip and change volume from the watch.
- Pass: each acts on the phone; a start with Score not running binds it and plays.
- Record: pass/fail each.

**F7 · One queue across devices** (W-6.1.4)
- Steps: on the watch, play next and remove (undo-first) in Up next; on the phone, add to the end.
- Pass: both edits are on both devices; the later edit's order wins; nothing outside the wrist's window is lost.
- Record: pass/fail.

**F8 · TIDAL through the phone** (W-6.1.5)
- Steps: from the watch, play a streamed track with Phone O near; then with Phone O away.
- Pass: near, it plays on the phone and looks like any track (no service named); away, "Needs your phone nearby".
- Record: pass/fail each.

**F9 · Podcasts** (W-6.1.3)
- Steps: play an invented show's episode on the watch at the speed and skip-silence set in Score; stop mid-way; resume on the phone.
- Pass: the speed and skip-silence as on the phone, pitch kept; the point reaches the phone within three minutes of play.
- Record: pass/fail; minutes for the point to arrive.

**F10 · Browse and voice search** (W-6.1.6)
- Steps: Browse → artists, albums, playlists, songs; search "Juniper Lane" by voice.
- Pass: rows scroll with the crown; search finds the invented artist; picking plays it.
- Record: pass/fail; seconds for search.

**F11 · Listening counted once** (W-6.1.8)
- Steps: play five tracks on the watch, two of them past half; then move to the phone and play one there.
- Pass: Score's listening history gains the watch's plays once each, and the moved track is not counted twice.
- Record: counts as seen.

**F12 · The Now playing tile** (W-6.1.7)
- Steps: swipe to the tile while playing and while paused; tap the wave, then anywhere else.
- Pass: the wave, the title and where it plays; the wave's tap pauses or plays once; elsewhere opens Now playing; it redraws within a
  second or two of a change.
- Record: pass/fail.

**F13 · Cadence tempo** (W-6.1.9)
- Steps: Browse → Match your steps; allow physical activity. Walk, then run, for ten minutes each, with tracks of known tempo queued.
- Pass: the tempo follows the steps; small changes stretch with the pitch kept; a large one fades to a queued track near the tempo
  over about five seconds; standing still keeps the tempo.
- Record: stretches heard (yes/no); fades (count); sounded off (yes/no).

**F14 · The permission dialog** (W-6.1.9)
- Steps: refuse physical activity once.
- Pass: one sentence on the screen says so; music plays on.
- Record: pass/fail.

**F15 · TalkBack in Wave** (W-6.1.1, W-6.1.6)
- Steps: TalkBack on; Now playing, Browse, Up next, the tile.
- Pass: every control is read; the wave is a control with its state.
- Record: anything not read.

**F16 · Layouts on both sizes** (W-6.1.1, W-6.1.7)
- Steps: F2, F10, F12 on a 41 mm and a 45 mm watch.
- Pass: nothing clipped.
- Record: per size.

**F17 · The log relay reaches Score's outbox** (W-6.1.2, W-6.1.4)
- Steps: use Wave for a day with Phone O near at times. Then in Score's Diagnostics export, look for lines from `Wave`.
- Pass: Wave's lines are there (words and counts only); no address, host, token or Drive id; the five-second poll is not in it.
- Record: lines seen (count); any that carry more than words.

## Group G — Beat

**G1 · Today's workout** (W-7.1.2)
- Needs: Constitution on Phone O with a planned week (invented: a strength day for Sam).
- Steps: open Beat on Watch O.
- Pass: today's session as planned, with the morning's swap or skip from the phone; a rest day says so.
- Record: matches the phone (yes/no); seconds to show.

**G2 · Sets and rests** (W-7.1.3)
- Steps: Start; tap anywhere when a set is done; let the rest run out.
- Pass: the set counts; the rest ring runs; it buzzes once at the rest's end.
- Record: pass/fail; buzz on time (yes/no).

**G3 · Stop is undo-first** (W-7.1.3)
- Steps: Stop mid-session, then Undo; Stop again and let it go.
- Pass: the undo resumes; the stopped session is kept and handed back as stopped.
- Record: pass/fail.

**G4 · Health Services readings** (W-7.1.4)
- Steps: a twenty-minute run outdoors, then a ride and a strength session.
- Pass: live heart rate throughout; cadence and distance on the run; distance on the ride; heart only for strength. No route kept.
- Record: which readings each kind showed.

**G5 · The session service and Ongoing Activity** (W-7.1.3, W-7.1.4)
- Steps: during a session, go to the face; then let the screen sleep for a full rest.
- Pass: the Ongoing Activity on the face with a stopwatch from Start; the rest still buzzes on time with the screen off; heart
  readings keep arriving.
- Record: pass/fail each.

**G6 · Ambient** (W-7.1.3)
- Steps: let the session screen dim.
- Pass: it stays drawn while dim and returns on raise.
- Record: pass/fail; how often it redrew if visible.

**G7 · Permissions on the first Start** (W-7.1.4)
- Steps: on a fresh install, Start a run; refuse the heart once, then allow it; allow physical activity.
- Pass: refused, the session still runs with one sentence saying so; allowed, readings come. The foreground start is accepted with
  only the heart or only physical activity granted.
- Record: what Wear OS asked (the permission's name, e.g. heart rate); pass/fail.

**G8 · Ease off, live** (W-7.1.5)
- Steps: during an interval run, hold above the top zone for over a minute; in a rest, stay high.
- Pass: Ease off buzzes and shows once for each; never from one reading; quiet for three minutes after.
- Record: buzzes (count); any that felt wrong, with the moment.

**G9 · Ease off never from a lost sensor** (W-7.1.5)
- Steps: loosen the band mid-session for a minute.
- Pass: no Ease off.
- Record: pass/fail.

**G10 · Texts in a set, buzz in a rest** (W-7.1.3, W-1.3.1)
- Needs: A5.
- Steps: have Robin text twice during a set; then rest; have Robin call during a set.
- Pass: the texts are held during the set and buzz in the rest; the call rings in the set.
- Record: pass/fail each.

**G11 · Do Not Disturb put back** (W-7.1.3)
- Steps: leave a set idle past twenty minutes; separately, force-stop Beat mid-session and reopen it.
- Pass: Do Not Disturb is back as before in both cases (the second on reopening Today).
- Record: pass/fail each.

**G12 · Checkpoints after a process death** (W-7.1.3, W-8.1.1)
- Steps: mid-session, `adb shell am force-stop com.storyworthtelling.constitution` on the watch; reopen Beat later with Phone O near.
- Pass: the session up to its last minute is handed back as stopped, once; the phone keeps one copy.
- Record: pass/fail; minutes lost.

**G13 · The hand-back** (W-8.1.1)
- Steps: finish a session with Phone O away; bring the phone near later.
- Pass: the session waits sealed on the watch and goes when the phone comes near; deleted from the watch only after `kept`.
- Record: minutes to hand back.

**G14 · Kept in Constitution** (W-8.1.1)
- Steps: open Constitution's Workouts on Phone O.
- Pass: the session is there; a second hand-back of the same session adds nothing.
- Record: pass/fail.

**G15 · Written to Health Connect** (W-8.1.1)
- Needs: A7.
- Steps: open Health Connect's data on Phone O.
- Pass: one exercise session with heart rate, distance and steps as recorded, and nothing else changed; a whole session's heart
  series accepted as one record.
- Record: pass/fail; records written (count).

**G16 · Zone limits from the roster** (W-8.1.3, W-7.1.5)
- Steps: with an invented birthdate on the household roster (Foreword), open Beat's Today; then after three sessions with history.
- Pass: limits arrive as heart rates only; with no birthdate and fewer than three sessions, none; the watch never shows an age or date.
- Record: limits present (yes/no) per stage.

**G17 · The beat told to Wave** (W-7.1.6, W-6.1.9)
- Needs: Beat and Wave from the same build.
- Steps: a run with music on the watch, Match your steps off.
- Pass: Wave's tempo follows Beat's beat; `adb logcat -d -s Wave` has `TEMPO follows Beat` (and `TEMPO follows Steps` once Match your
  steps takes over).
- Record: pass/fail.

**G18 · "Watch and page" in the digest** (W-8.1.2)
- Steps: in a week with sessions and ink, wait for Saturday's digest on Tablet O.
- Pass: the workouts page has a calm "Watch and page" set of lines (checked off with nothing on the watch, crossed out but on the
  watch, stopped before the end, Ease offs as a count); words and counts only.
- Record: lines seen; any that read wrong.

**G19 · The eating-out card** (W-9.1.3)
- Steps: on a day the meal plan says eating out (invented: dinner at Juniper's), wait for the dinner hour on Watch O. On another,
  a home dinner. Restart the watch before one dinner hour; before another, update Beat (D4, or `adb install -r`).
- Pass: one silent card at the hour when away, once a day; a tap dismisses; nothing at home. After the restart the alarm comes back
  (tag `Beat`: `BEAT the dinner check comes back after a restart`, then `BEAT dinner:` at the hour); after the update likewise
  (`BEAT the dinner check comes back after an update`). A watch a release behind with this phone still gets its workout.
- Record: card seen (yes/no) per day; minutes late; the verdict words; re-armed after the restart and after the update (yes/no).

**G20 · An old watch with a new phone** (W-9.1.3, W-7.1.2)
- Steps: on Watch P (updated by hand, so perhaps a release behind), open Beat against Phone P on the newer build.
- Pass: Today still shows; no card if the watch has no dinner ear; the phone's log shows no refusal it cannot explain.
- Record: pass/fail; the `CONTRACT beat/dinner:` lines.

## Group H — Body: the watch's day through Fitbit

**H1 · Steps and resting heart rate arrive** (W-9.1.1)
- Steps: wear Watch O for a day **with no Beat session** (on a workout day Beat's own written-back steps read as `constitution`); next
  morning, read Constitution's Body trail (Diagnostics export) for yesterday.
- Pass: `body yesterday …` lines say steps and resting heart rate arrived, written by `fitbit`; not "nothing arrived" or "only empty
  records".
- Record: the writer word per signal; record counts.

**H2 · Sleep stays Fitbit's** (W-9.1.2)
- Steps: sleep wearing Watch O on the bed; next morning read the same trail and Body's bed comparison.
- Pass: sleep arrived from `fitbit`; Body compares it with the bed as P13 does.
- Record: the writer word; compared (yes/no).

**H3 · With the app closed** (W-9.1.1)
- Steps: leave Constitution closed for a day; read the trail after the background pass.
- Pass: the same arrivals are seen without opening the app.
- Record: pass/fail; the hour Fitbit's records showed up.

## Group I — Her watch

**I1 · Installed by hand** (W-9.2.1)
- Steps: follow plan §7's steps for her watch on Watch P and Phone P.
- Pass: Wave and Beat install from `watch-latest` with `adb install -r`; no Dash, installer or face.
- Record: pass/fail; Watch P's size (for the 45 mm checks).

**I2 · Nobody marked says NoOwner** (W-9.2.1)
- Steps: before Constitution → Household marks her phone as delivering for her, open Beat on Watch P.
- Pass: Phone P's log has `BEAT beat/today: NoOwner`; after marking her, Today shows her workout.
- Record: pass/fail.

**I3 · Her Wave and her TIDAL** (W-9.2.1, W-6.1.5)
- Steps: on Watch P, Wave's own Drive consent; play her Drive music; play a streamed track through Phone P.
- Pass: her music, her TIDAL login; if TIDAL rotates her refresh token, the line `TIDAL refresh token rotated; backed up to this
  person’s vault`.
- Record: rotation seen (yes/no) and its line.

**I4 · Her sessions stay on her phone** (W-9.2.1, W-8.1.1)
- Steps: a session on Watch P; check Phone P's Constitution and Health Connect, then Phone O's.
- Pass: on Phone P only; Phone O's planner and digest have no trace of it.
- Record: pass/fail.

**I5 · Her digest** (W-9.2.1, W-8.1.2)
- Steps: Saturday's digest on Tablet P.
- Pass: her watch lines and Ease offs on her own tablet.
- Record: pass/fail.

**I6 · A stale build** (W-9.2.1)
- Steps: after a contract change on `main`, leave Watch P un-updated for a week.
- Pass: the weekly log shows contract refusals, not silence; an `adb install -r` clears them.
- Record: refusals seen (yes/no).

## Group J — The weekly log loop reading the watch lines

**J1 · Wave's lines reach Drive** (W-6.1.2, W-6.1.4)
- Steps: after a week of F, read the Sunday digest of the log loop for Score.
- Pass: the `Wave` source's lines are there, by severity, words and counts only.
- Record: groups seen.

**J2 · Beat's lines reach Drive** (W-7.1.3, W-8.1.1)
- Steps: the same for Constitution's `Beat` source (relayed on `/beat/log`).
- Pass: lines present; none with a reading, time or zone.
- Record: groups seen.

**J3 · Dash and the update lines** (W-4.1.1, W-3.1.3)
- Steps: the same for Post's `DASH` lines and Flyleaf's watch update lines.
- Pass: present, payload-free.
- Record: groups seen.

**J4 · Body's day and the dinner verdicts** (W-9.1.1, W-9.1.3)
- Steps: the same for `body yesterday …`, `BEAT beat/dinner:` and `BEAT dinner:`.
- Pass: a stopped pipe would show as WARN; the dinner verdicts as words.
- Record: groups seen.

## Group K — Constants nobody has evidence for

Each was chosen, not measured. Bring back what the device showed beside each; a constant that is wrong reopens its PBI.

**K1 · Ease off's rule** (W-7.1.5)
- Constants, Ease off (`ExertionWatch`): above the maximum for 60 s (`ExertionWatch.AboveFor`); a rest judged 60 s in
  (`RecoveryWindow`); recovered means down 12 bpm (`RecoveryDrop`) or below zone 4's floor; `Confirm` 15 s, `LeastReadings` 3,
  `LongestGap` 15 s; three minutes' quiet after (`Quiet`).
- Constants, the zone limits (`ZoneLimitsFromHistory`, on the phone): the history's peak is a rate held for 60 s (`SustainedFor`),
  raised at most 5 beats over Tanaka (`ZoneLimitsFromHistory.HistoryRaiseCap`); Tanaka's 208 − 0.7 × age, the 50–90 % floors, the
  three-session minimum, the 250 clamp.
- Bring back: from G8 and G16, whether Ease off came when it should and the limits felt right.

**K2 · Beat's waits** (W-7.1.2, W-8.1.1)
- Constants: `BeatWaits` (find 5 s, deliver 10 s, today 20 s, kept 30 s, ticker 250 ms), `BeatWaits.Health` (10 s),
  `BeatWaits.Checkpoint` (2 s), `BeatReplies`, `BeatReplies.CalendarWait` (5 s), `TodayHold.Fresh` (10 minutes).
- Bring back: any Today or hand-back that timed out (the log's outcome words).

**K3 · The hand-back's pace** (W-8.1.1)
- Constants: `HandBackPace` (1 minute least, 30 most, 30 held), 120-day retention, the batch of 5, the series cap of 1,440 points.
- Bring back: from G13, minutes to hand back; whether a long run's series was thinned.

**K4 · The session's keep** (W-7.1.3)
- Constants: `SessionCheckpoints.Every` (1 minute), `SessionKeep.IdleAfter` (20 minutes), `SessionKeep.Unwatched` (1 s),
  `SessionReadings.GapAfter` (30 s), `WatchIdentity.BeatSessionNotificationId` (an id, for the record).
- Bring back: from G5, G11, G12.

**K5 · Beat's screens** (W-7.1.3, W-7.1.5)
- Constants: `EaseOffScreen.Shown` (10 s), `BeatLayout.SetHeart` (1.32), `MovingWidth` (0.5 of the radius), Stop's place (1.7 of the
  radius), Today's quiet line (1.68).
- Bring back: anything clipped or too brief on either size.

**K6 · The beat to Wave** (W-7.1.6)
- Constants: `TempoPace.Least` (2 s) and `Resend` (5 s), `TempoLead.Fresh` (15 s).
- Bring back: from G17, whether Wave lagged or flapped.

**K7 · The dinner** (W-9.1.3)
- Constants: `DinnerCard.Retry` (15 minutes), `DinnerCard.MaxReAsks` (3), the ten-minute alarm window, `BeatWaits.DinnerCheck`
  (9 s), `BeatLimits.LongestDinner` (6 hours).
- Bring back: from G19, minutes late.

**K8 · Health Connect** (W-8.1.1)
- Constants: `WRITE_STEPS` as the permission covering `StepsCadenceRecord` (read from the record's name); `BeatWriteAsk.RequestCode`
  (an id, for the record).
- Bring back: from G15, whether the cadence record was written.

**K9 · Cadence tempo** (W-6.1.9)
- Constants: 90–180 steps a minute, a 3 % band, 10 s to settle, 20 s between changes, a 5 % stretch, a 5.5 s fade.
- Bring back: from F13.

**K10 · Wave's player and relay** (W-6.1.2, W-6.1.3, W-6.1.4)
- Constants: the look-ahead (a minute, 8 MiB), a resume point after 10 s, an episode's point every 3 minutes, 30 s from the end, the
  five-second ask, one log batch a minute, the ring's 200 lines and 32 KB, the tile settling after 1 s.
- Bring back: from F4, F9, F12, F17.

**K11 · Dash's waits and windows** (W-4.1.1, W-5.1.5, W-5.1.9)
- Constants: the 64 KB message budget and the 10 s grace; the waits (5 s, 10 s, 20 s, 80 s) and the two minutes' clock slack; the
  call note's 30 minutes, a minute's slack and 90 s ring allowance; the repeat caller's fifteen minutes; the tile's ten minutes, the
  arrival's two minutes and the 32 remembered.
- Bring back: from E2, E9, E10, E12, E13.

**K12 · The installer and updates** (W-3.1.2, W-3.1.3)
- Constants: the three days less an hour for a let-go session; the Data Layer waits under WorkManager's ten minutes less a minute.
- Bring back: from D5, D6.

**K13 · Dash's limits and Post's waits** (W-4.1.1, W-5.1.2, W-5.1.5)
- Constants: `DashLimits` (24 people, 16 messages, 16 mail lines, 12 members, 8 attachments, a message's words to 640 characters, a
  wrist's text to 4,000, 64 KB a message); Post's waits (a turn 60 s, the gate 30 s, the bridge 10 s, an answer 15 s); the Rolodex's
  200 a page and at most 20 pages; a photo's 40 KB, 240 px and 30 s wait; the token's life of at most 45 minutes, renewed 5 minutes
  before; the after-call waits `JustEndedCall.SightingLag` (10 s), `ElsewhereLongest` (4 h), `DashReplies.BridgeCallWait` (15 s)
  and `FetchWait` (15 s).
- Bring back: from E1, E4, E6, E8, E10: anything cut short (a list that stopped, a message trimmed), and any answer that timed out.

**K14 · Wave's limits and waits** (W-6.1.2, W-6.1.4, W-6.1.8)
- Constants: `WaveLimits` (40 tracks a page, 500 queue items, 50 episodes a page, 200 shows, 100 signals a batch); `WaveWaits`
  (find the phone 5 s, hand it a message 10 s, the keys answer 50 s, the watch's own account 30 s); Score's start when it isn't
  running, `WaveReplies.ConnectWait` 8 s, held 10 s; one play counted once within 15 minutes either side; the token asked again after
  a minute, fifteen, or the owner's OK.
- Bring back: from F1, F6, F7, F10, F11: a library cut short, a start from the wrist that missed, a play counted twice.

**K15 · Beat's limits and the week** (W-7.1.2, W-7.1.3, W-8.1.2)
- Constants: `BeatLimits` (30 exercises, 20 sets, rests to 10 minutes, sessions to 6 hours, heart 25–250, cadence to 300); a strength
  rest of 90 s and the zones per kind (mobility 1, walk 2, everything else 3); two Ease off sessions in a week ease the next to two
  sessions, one holds back the fourth.
- Bring back: from G1, G2, G8 and the next week's plan after G18: whether the rest and zones suited the session, and whether the
  eased week was right.

## Group L — Battery over a real day (risk R6)

**L1 · A real day** (W-10.1.2, W-6.1.2)
- Steps: Watch O charged full at 7 a.m.; a normal day with Dash, an hour of Wave over LTE with the phone at home, and one Beat
  session. Note the battery every few hours.
- Pass: the owner's call (A7): it lasts until bedtime, or the owner decides it is acceptable.
- Record: the percentage at each note, and the hour it would run out.

**L2 · A day with the phone near** (W-10.1.2, W-6.1.4)
- Steps: the same day's pattern with Phone O always near (Bluetooth).
- Pass: as L1.
- Record: as L1, to compare against LTE.
