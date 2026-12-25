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

To be written with release 3. The outline is in the plan's §10.

## D — Release 3 fallback: factory reset and adb provisioning

Only if C's transfer fails. To be written with release 3.

## E — The watch installer under Hardcover's package

To be written with release 3.

## F — The log loop picking up Hardcover's outbox

Covered by B9 for release 2. Release 3 adds the active policy lines.

## G — Release 4: Flyleaf with no lockdown code

To be written with release 4.
