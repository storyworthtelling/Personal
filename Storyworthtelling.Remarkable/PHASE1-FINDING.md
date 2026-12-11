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
