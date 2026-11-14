# Task: Optimize Clipber (query path, file-based images, local perf logging)

## Context

WPF .NET 8 app, EF Core + SQLite. Live DB is ~435 MB (16,915 clips, 1,056 images, ~403 MB in the `ImageData` blob column). Every search calls `QueryStructuralAsync`, which does `.ToListAsync()` with no `Take`, no projection and no `AsNoTracking`, loading all blobs into memory. `VaultViewModel.ReloadAsync()` then runs `CountAsync` and `SearchAsync`, so this happens twice per search.

## Hard rules

- Stay on .NET/WPF. No Rust, no Tauri.
- Zero network calls. All logging and metrics stay local.
- Never log clip content, only operation names, durations, counts, sizes and ids.
- Do not write comments in code.
- Use the real DB path (`%APPDATA%\ClipboardVault\vault.db`), not the one in the README.
- Back up `vault.db` before any migration.
- Keep existing behavior and UI working. Do not touch unrelated code.

## Phase 0: Baseline

1. Add Phase 3 logging first (or at minimum Stopwatch timings) so before/after numbers exist.
2. Record baseline: search latency on the Vault window, popup open time, working set and GC heap after startup and after 5 searches.

## Phase 1: Fix the query path

1. `StorageService.QueryStructuralAsync`: add `AsNoTracking()`, project into `ClipEntry` without `ImageData`, and keep the tag includes as projected `ClipEntryTags`.
2. Add `StorageService.GetImageDataAsync(int id)` (or the file-based equivalent from Phase 2) and call it only when a clip is selected for preview or paste.
3. Replace `ClipSearchService.CountAsync` + `SearchAsync` with one `SearchPageAsync(SearchQuery)` returning `(List<ClipEntry> Items, int Total)`. Update `VaultViewModel.ReloadAsync()` to call it once.
4. Push as much filtering as possible into SQL (type, pin, tag, source app, date). Keep in-memory `Matches` only for fuzzy and regex modes.
5. Popup query: apply `.Take(50)` at the SQL level.
6. Make sure DbContexts are short-lived (one per operation) and nothing keeps a long-lived tracked context.
7. Virtualize the vault and popup lists (`VirtualizingStackPanel`, recycling mode) and use page-size loading.

## Phase 2: Images as files

1. Add columns to `ClipEntry`: `ImageHash` (string), `ImageWidth`, `ImageHeight`, `ImageSizeBytes`, `Thumbnail` (byte[], PNG or JPEG, max about 20 KB, longest side about 160 px).
2. Create `ImageStore` service:
   - Root: `%APPDATA%\ClipboardVault\images\<first 2 hash chars>\<hash>.png`
   - `SaveAsync(byte[])`: compute SHA-256 hex, write the file only if it does not exist, return hash.
   - `GetPath(hash)`, `ReadAsync(hash)`, `DeleteIfUnreferencedAsync(hash)`.
   - Write to a temp file then move, so partial files never exist.
3. `ClipboardMonitor` / `StorageService`: on image capture, save the file, generate the thumbnail, store only metadata and hash in the DB.
4. Deletion and retention cleanup: when removing a clip, delete the image file only if no other row has the same `ImageHash`.
5. List views bind to `Thumbnail`. The full image loads from disk only for the preview pane and for copy/paste.
6. EF migration plus a one-time data migration that runs at startup and is safe to re-run:
   - Back up `vault.db` to `vault.db.bak`.
   - For each row with `ImageData` not null: write the file, compute the hash, generate the thumbnail, fill the new columns, set `ImageData` to null. Process in batches of 50 and dispose the context per batch to keep memory flat.
   - After all rows are done, drop the `ImageData` column, then run `VACUUM`.
   - Log row count, files written, duplicates skipped and elapsed time.
7. Orphan cleanup: on startup (low priority, background), delete image files with no DB reference.

## Phase 3: Local logging and metrics

1. Packages: `Serilog`, `Serilog.Sinks.File`, `Serilog.Formatting.Compact`.
2. Configure in `App.xaml.cs` before anything else runs:
   - `CompactJsonFormatter` file sink at `%APPDATA%\ClipboardVault\logs\perf-.json`
   - daily rolling, `retainedFileCountLimit: 7`
   - flush with `Log.CloseAndFlush()` on exit
3. Add `Services/Perf.cs`:
   - `Meter` named `Clipber`
   - `Histogram<double>` `clipber.op.duration` (ms) tagged by `op`
   - observable gauges: working set MB, GC heap MB, gen2 collection count
   - `Perf.Init()` and `Perf.Measure(string op)` returning an `IDisposable` that records the histogram and writes a Serilog line `{Op} {Ms}ms`
4. Wrap these operations with `Perf.Measure`:
   - `search.query` (DB fetch)
   - `search.filter` (in-memory filter)
   - `search.total` (keystroke to results bound)
   - `popup.open` (hotkey press to window shown)
   - `paste.total` (select to Ctrl+V sent)
   - `capture.text` and `capture.image` (clipboard event to saved)
   - `db.migration` and `images.orphan_cleanup`
5. EF Core command timing via `options.LogTo` filtered to `RelationalEventId.CommandExecuted`, logged at Debug to the same sink. Do not log parameter values or SQL parameters containing clip text (keep `EnableSensitiveDataLogging` off).
6. Log unhandled exceptions (`DispatcherUnhandledException`, `TaskScheduler.UnobservedTaskException`, `AppDomain.UnhandledException`).
7. Replace the existing `Debug.WriteLine` calls in `ClipboardMonitor` with `Log.Warning`.

## Acceptance criteria

- Search on a 17k-clip DB returns in under 100 ms (`search.total`, p95), and does not allocate more than a few MB per search.
- Working set after startup and after 20 searches stays under 150 MB.
- `vault.db` shrinks from ~435 MB to under 20 MB after migration and `VACUUM`.
- Images still display in lists (thumbnails), preview (full image) and paste correctly.
- Copying the same image twice creates one file and two rows (or one row, per existing dedupe behavior).
- Deleting a clip removes its image file only when unreferenced.
- Migration is idempotent and leaves `vault.db.bak` in place.
- Log files appear in `%APPDATA%\ClipboardVault\logs` as JSON lines and contain no clip text.
- Existing tests pass (`dotnet test`). Add tests for `ImageStore` (save, dedupe, delete-if-unreferenced) and for `SearchPageAsync` (paging and total).

## Deliverables

1. Code changes for all phases.
2. A short before/after table: search p95, popup open, working set, DB size.
3. A list of changed files and any new package references.
4. Update README: correct the DB path, mention the image folder and log folder.

## Work order

Phase 3 (logging) first, then Phase 1, then Phase 2, then re-measure and fill the before/after table.
