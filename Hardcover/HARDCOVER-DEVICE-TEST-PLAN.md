# Hardcover — device test plan

The checks no test here can make, one group per release (`HARDCOVER-PLAN.md` §10). Record results in your own copy in Drive, not in this repository. A failed check reopens its release in the plan.

`Hardcover.Tests/Guard/DeviceTestPlanTests` fails if a group from the plan's outline has no section here.

## A — Release 1: Flyleaf prepares

- **A1.** After a policy pass, `storyworthtelling-hardcover-sealed.json` is in My Drive. It doesn't open as plain text.
- **A2.** Long-press a book → **Unshelf**: the book leaves the shelf and the app stays blocked. The dog-ear's Undo brings it back.
- **A3.** Flyleaf's log has a `LOCKDOWN backup written` or `LOCKDOWN backup unchanged` line after each policy pass. It carries no package, site or account.

## B — Release 2: Hardcover ships passive

- **B1.** Within six hours of the main build, Flyleaf installs Hardcover from `apps-latest` with no adb and no prompt. Settings → Apps lists Hardcover with its three-gears icon.
- **B2.** There is no Hardcover icon on the shelf or anywhere a launcher would show one.
- **B3.** Flyleaf → Settings → Advanced shows **Hardcover…**. It opens Hardcover's screen, which says "Flyleaf holds the lockdown until it hands it to Hardcover."
- **B4.** The screen says Flyleaf has handed over the vault passphrase. (If it doesn't, the Diagnostics export has a `CONTRACT vault-handover` line saying why. Flyleaf tries again a day later.)
- **B5.** **Sign in to Google** shows one consent screen for Drive. After you allow it, the sign-in button goes away.
- **B6.** **Read the file now**: under "The lockdown file", the screen lists approved apps, suspended apps, sign-in sites, reset-protection accounts, ratings and the Admin wait. Compare those counts with Flyleaf's Admin screen; they should match.
- **B7.** Nothing changed on the phone: same apps suspended, the status bar still disabled by Flyleaf, Admin mode still Flyleaf's. Hardcover's log has `POLICY skipped: not owner` once per process and no `POLICY` line that applied anything.
- **B8.** Hardcover can't be opened from another app: `adb shell am start -n com.storyworthtelling.hardcover/.AdminActivity` is refused with a permission error.
- **B9.** Hardcover's log reaches Drive with the next Saturday upload. The weekly digest lists `PolicyWorker`, `UpdateWorker` (skipped: not owner) and `LoopUploadWorker`, with no missed cadence.

## C — Release 3: the transfer

Install release 3 of both apps from `apps-latest` as they arrive: Hardcover first (held 7 days), then Flyleaf (held 72 hours). Nothing here needs adb except C21. Each check names what the log should say; look in Flyleaf's and Hardcover's diagnostics screens.

- **C1.** Before the transfer, Flyleaf → Settings → Advanced → **Hardcover…** opens Hardcover's screen and no longer says "Blocked by policy" (group B's failure). Under "The lockdown file" it lists what Flyleaf's Admin screen does.
- **C2.** With no Admin or locked session open, Flyleaf's next policy pass (unlock the phone, or install anything) logs `TRANSFER done`. Until Hardcover release 3 is on the phone it logs `TRANSFER refused: hardcover-too-old` once.
- **C3.** Hardcover's log says `TAKEOVER done` and applies a full policy pass straight after; Flyleaf's says `POLICY skipped: not owner (Hardcover holds the lockdown)` once. Settings → Security → Device admin apps lists Hardcover as the device owner.
- **C4.** Every restriction still holds after the transfer: no VPN in Settings, no "install unknown apps", developer options gone, the hotspot closed while on a saved network, no new account outside Admin mode, no status bar, Chrome suspended, an app rated M still hidden, a Play app not yet approved still suspended, every unshelved app that was suspended still suspended.
- **C5.** The shelf is still home after a reboot, and a link from Post opens in Hardcover's browser (its page frame, the Blocked page for a site off the list). A link from Plate's QR scan and from Score does the same.
- **C6.** Flyleaf → Settings → **Admin** opens Hardcover's Admin screen, not Flyleaf's. Asking to unlock starts the 6-hour wait; once open, Chrome runs and the session ends itself after 60 minutes.
- **C7.** In Admin mode: unsuspend an app, approve a waiting Play app, add a sign-in site, set reset protection, and read the policy log. Each takes effect at once and survives a reboot.
- **C8.** Long-press a book → **Unshelf and suspend**: the book leaves the shelf and the app won't open from the Play Store. Flyleaf's log says `SUSPEND ask: kept`.
- **C9.** Do C8 again and tap the dog-ear's undo within its window: the book is back and the app opens. `SUSPEND undo: kept`. Undo after the window is refused (`SUSPEND undo: refused`) and the app stays suspended until Admin mode unsuspends it.
- **C10.** A suite app (Post, Score) has no **Unshelf and suspend** on its card.
- **C11.** Open an app and close it within ten seconds: it leaves the shelf and is suspended by Hardcover (`SHELF NEWS hidden-for-now`); **Bring back** in Flyleaf's Settings releases it when the wait ends.
- **C12.** Pulp: play a title on a locked hand-off. The service opens pinned, Home ends it, and Flyleaf's log says `locked-open` sent to Hardcover with Hardcover's answer `ok`.
- **C13.** During C12, have someone call. The answer screen comes up over the pinned service, and the call can be answered and ended.
- **C14.** Pulp's timed release: release a title for 30 minutes. It opens, and it locks again when the time is up.
- **C15.** The hotspot gate: with Wi-Fi on and no saved network in range for two minutes, the hotspot opens; Flyleaf's Connectivity row says why it is closed the rest of the time (Hardcover's words).
- **C16.** A call while the phone is in use (Post or Score open): the answer screen comes up. Flyleaf's log says `RING relayed through Hardcover`.
- **C17.** A call while the phone is locked and dark: the answer screen comes up over the lock screen.
- **C18.** If C16 or C17 failed, Flyleaf's log says `RING fallback posted (full-screen allowed)` or `(full-screen not allowed)`; note which, and whether the full-screen notice opened the answer screen.
- **C19.** The next Flyleaf build arrives and installs with no prompt, updated by Hardcover (Hardcover's update log names it). Flyleaf's own update log says `UPDATE skipped: not owner (Hardcover installs the phone's apps)`.
- **C20.** Hardcover's own next build waits 7 days from its release before it installs (`held`).
- **C21.** `adb uninstall com.storyworthtelling.hardcover` and `adb uninstall com.storyworthtelling.focusphone.launcher` are both refused.
- **C22.** The watch still gets its APKs from Flyleaf (H53): a new watch build arrives on the watch within a day.
- **C23.** A week on, Hardcover's log reaches Drive with the Saturday upload, and the digest shows no missed cadence for its workers.

## D — Release 3 fallback: factory reset and adb provisioning

Only if C's transfer fails. To be written with release 3.

## E — The watch installer under Hardcover's package

To be written with release 3.

## F — The log loop picking up Hardcover's outbox

Covered by B9 for release 2. Release 3 adds the active policy lines.

## G — Release 4: Flyleaf with no lockdown code

To be written with release 4.
