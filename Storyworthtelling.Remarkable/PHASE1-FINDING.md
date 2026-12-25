# Phase 1 finding: reMarkable list / read / delete

Written from reading the code only. No device, no live cloud, no real logs were available.

## What the code does
`RemarkableStorageClient` makes four calls, all against one route, `https://internal.cloud.remarkable.com/doc/v2/files`:

| Operation | Call | Evidence it works |
|---|---|---|
| Upload | `POST` with `rm-meta` and `rm-source: RoR-Browser` | Exercised daily (Foreword). |
| EnsureFolder | `GET` list, then `POST` type=collection | Comment says "reconstructed ... first live run verifies". |
| ListRecent | `GET /doc/v2/files` | Comment says "not exercised ... needs verification". |
| DownloadByTitle | `ListRecent`, then `GET /doc/v2/files/{id}` with `Accept: application/pdf` | Same. |
| MoveToTrash | `DELETE /doc/v2/files/{id}` | Same. |

The `RoR-Browser` source is the upload-only "Read on reMarkable" route. Nothing in the repo shows that GET or DELETE exist on it. The existing test `ARefusedList_NamesTheMethodTheRouteAndWhatTheServiceAllows` was written for a 405 whose `Allow` header is `POST, OPTIONS`, which suggests that is what the device logs showed.

## How this explains the three symptoms (hypothesis, unconfirmed)
1. **Deleting yesterday's files does nothing.** `MoveToTrash` is a guessed DELETE. Foreword, Index and Constitution all call it, so one wrong route breaks every caller the same way.
2. **Pen marks "usually need more confirmation" and prayers never come back.** Read-back is `DownloadByTitle`, which first needs the list to work. Where it does work, the result is flattened PDF, and whether annotations are rendered into it is only a comment ("when the cloud can render them").
3. **Constitution can't write some documents.** `WorkoutDocumentDelivery` and `MealDocumentDelivery` call `LookUp` (a list) before they deliver, and a failed list returns early with no upload. So delivery depends on an operation that may not exist. Upload itself is not the problem.

## What I could not determine
- The actual status line the failing calls return. The client already logs method, route and `Allow`; that line from the diagnostics export decides everything below.
- Whether the cloud has any list/delete on this route at all.

## Options
- **A. Make delivery not depend on list (small, safe).** If the list fails, upload anyway, and record locally what was uploaded (title, date) so the next run knows what is stale. Fixes Constitution's blocked writes whatever the cloud does. Does not fix deletion or read-back.
- **B. Move list/read/delete to the cloud's sync API.** The sync protocol is blob/hash based and substantially larger than the current client. Real fix for deletion and read-back, and a multi-session job. I would not start it without the failing log line, since I can't reach the cloud from here to check the wire format.
- **C. Stop depending on read-back for undo.** Post's undo and the page review could use something else, but that drops your pen-mark design.

## Recommendation
1. This weekend: do A, test-first, in the shared library and the two Constitution deliveries. Add a test per symptom with a faked tablet.
2. You: paste the failing `reMarkable list/trash failed ... [GET /doc/v2/files; allows ...]` line from a diagnostics export (counts only, no content), so B can be scoped.
3. If the log confirms the route is upload-only, B becomes its own phase and Phase 6 (pen-mark undo) waits on it.

## Resolved, 25 December 2026
The sections below and above are the record of the guess; this is what was wrong.

1. **The document route is upload-only.** `GET /doc/v2/files` answers 405, in our logs every week since November.
2. **The sync route was refused for a missing header.** The live reply logged in the week of 20 December (issue #512) is a 400: a blob is only handed over when `rm-filename` names it as it was stored (`root.docSchema`, `<id>.docSchema`, `<id>.metadata`, `<id>/<page>.rm`). The client sent it on writes and never on reads.
3. **Written-on pages were refused by our own code.** Behind the header, any page with strokes was a 501. The cloud never puts ink and PDF together, so `Ink/` now reads the ink files (version 6) and draws them on.
4. **The trash write would have been refused too.** The cloud takes only a schema 4 root, sorted by id and named by the SHA-256 of its text (the maintained ddvk/rmapi client); ours echoed the schema it read and named the root by its entries' hashes. A schema 4 document index names its owner in the header line, which the parser refused.

Sources: ddvk/rmapi (`api/sync15`, `encoding/rm/v6.go`, `annotations/pdf.go`) and ricklupton/rmscene. **Still not run against the live cloud from here.** The lines to look for are `REMARKABLE sync read: ok … marks=n` and `REMARKABLE sync trash: ok`.

## Status after the build
- **A (corrects the section above):** Constitution's deliveries already went ahead on a 405 or 501 listing (commit fb97139), which also confirms the 405 reading. Added: a 404 counts the same. Replacements still leave the old page when the tablet can't be listed, so a second document is never made.
- **B (best attempt, never run against the live cloud):** `RemarkableSyncClient` lists, trashes and reads through the sync protocol. `RemarkableStorageClient` tries the document route first and falls back on 404/405/501, remembering a refused listing for six hours. If the sync route fails too, callers still see the document route's original status, so A's behavior holds.
- **Read-back does not flatten pen strokes.** A page with strokes is refused with 501 rather than returned as a blank PDF, since Constitution would record that as a skip. Rendering strokes is not done.
- **Logging** goes through `LogSources.Remarkable` in all five heads. Lines carry the step, status, method, route with ids left out, allowed methods and the reply's shape (JSON key names, text size), never a title, id or value. The native heads' trail drops non-problem lines, so only failures reach Android logs.
- **Unverified:** the host and paths, the index schema (3 and 4 handled), the upload headers (`rm-filename`, `x-goog-hash`), the root PUT body, and the Android heads, which could not be compiled here (no SDK).
