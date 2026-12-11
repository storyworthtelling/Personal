# Foreword chores: device test plan

Nothing in the chores work has met a device, a live Google account or a real Drive. This plan is what you run, with both phones and both reMarkables, to find out. Record results in your **own copy in Drive, not in this repository** (the file would carry real calendar entries and names). A failure goes back as a bug against the section's phase.

Names below (Sam, Lee) stand for you and Ashley. Times are examples.

## Before you start

1. Both phones run the build from this branch's first `main` build (Foreword checks its own build line in Settings).
2. Household screen: both adults are listed with their Google addresses, the family calendar, dinner start and length, and the children's bedtime.
3. After the first chore is added on your phone, share `storyworthtelling-foreword-chores.json` in Drive with Ashley's account as **editor**. Same step as the household file.
4. Your calendar must be writable by your account; Ashley's calendar writable by yours only if you want your phone to write her blocks (hers will write them itself otherwise).

## A. Shared section and chore file (Phase 1, 4b)

| # | Do | Expect |
|---|----|--------|
| A1 | Tasks, tap Add a chore, write "wipe the kitchen counters, 10 minutes", Read it back, Accept | It appears under Shared as "Not planned yet" with its minutes. Nothing appears under Yours |
| A2 | Add a chore with the phone in airplane mode | Kept as you wrote it; prints later; no error wall |
| A3 | Open the chore, tap Send to (the other adult) | The line now says "For" that person; on Ashley's phone it shows after her next Tasks open |
| A4 | Add a piece "sort the shelves", 20 min, to a 60 minute job | Piece sits under the job; the job's minutes now show the open pieces' total |
| A5 | Minutes More / Less | Moves by 15; never below 1 |
| A6 | Take it off the list, then Undo from the dog-ear within the window | Chore returns with its pieces' parent link intact |
| A7 | Open the Tasks list in the Google Tasks app side by side | Foreword wrote nothing to Google Tasks. Existing open Google tasks were absorbed once and not again |
| A8 | Edit the same chore on both phones, different fields | After syncs both edits survive |
| A9 | Remove the passphrase on one phone | Shared section says why it can't read; no write over the Drive file |

## B. Caps (Phase 4b)

| # | Do | Expect |
|---|----|--------|
| B1 | Settings, Chores, Chore time | Defaults: 30 min weekdays, 90 weekends, per adult |
| B2 | Set Sam's Wednesday to None | Next plan puts no chore on Sam's Wednesday |
| B3 | Set Lee's caps on Lee's phone | Both phones show the same values after sync |

## C. Planning and Task time blocks (Phases 2, 3, 4a)

Set up a weekday with: a 9:00 to 17:00 work block, a 12:00 to 12:30 meeting, dinner 17:30 to 18:30, bedtime 19:30.

| # | Do | Expect |
|---|----|--------|
| C1 | Run Deliver with three small open chores | At most 3 chores, in at most 2 stretches, each stretch at least 15 minutes, none over meetings or dinner |
| C2 | Open Google Calendar | One "Task time" event per stretch, chores and minutes in the notes. The 6:45 workout and other events untouched |
| C3 | Run Deliver again | No duplicate Task time events |
| C4 | Move a meeting onto a block, Deliver again | The block moves to a free gap, same event |
| C5 | Add a 45 minute chore on a 30 minute weekday | It is not planned that day and meets the weekend |
| C6 | A day with no gap of 15 minutes | No chores and no block that day |
| C7 | Run Deliver at 3 pm | No block is planned earlier than now |
| C8 | Unshare the calendar from the owner's account | Log names the person; the other person's blocks still written |
| C9 | A day with a Constitution workout and meal | No collision with either |

## D. Two phones (Phase 4a lease)

| # | Do | Expect |
|---|----|--------|
| D1 | Deliver on your phone, then on Ashley's | Yours assigns; hers only plans her own chores and writes only her blocks |
| D2 | Leave your phone off for more than 48 hours | Hers plans for both and writes both sets of blocks |
| D3 | Your phone returns | It resumes planning; no doubled blocks |
| D4 | A phone not signed in as a household adult | Does nothing, logs "not this phone" |

## E. The page (Phase 4a)

| # | Do | Expect |
|---|----|--------|
| E1 | Read the morning's checklist on each reMarkable | A "Shared" section under the three bands, only that person's chores, each with minutes |
| E2 | A chore left unticked | It prints again the next morning with no cap |
| E3 | A repeating chore missed for four days | Printed once |
| E4 | A job with pieces | Its pieces print as "20 min · part of Garage"; the job itself does not |
| E5 | Calendar page | The Task time blocks appear on it |
| E6 | Task bands | Before-work tasks land in Morning, after-bedtime in Evening; weekends use the normal work start |

## F. Done marking (waits on the read-back project)

Tick a Shared chore on the page. Once read-back calls `ChoreTicks.Match` and `ChoreFile.CompleteAsync`: the chore leaves the next morning's page, a repeating one returns on its next day, nobody's tick reaches the other person's chore. Until then this section is **not testable**.

## G. Quiet

1. No notification arrives from any of this on either phone.
2. Ashley never has to open Foreword; she sees Task time in Google Calendar and her page.
3. Nothing counts or compares who did what.

## Constants nobody has evidence for

Record what you actually saw: 15 minute minimum gap, 3 chores and 2 stretches a day, 7:00 to 20:00 default window, 48 hour lease, default minutes guess of 10, 30 and 90 minute default caps. Say which felt wrong.
