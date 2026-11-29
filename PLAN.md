# Mess Cleanup — Jellyfin Plugin Plan

> A "cleanup my mess" plugin for **Jellyfin 10.10.x**: find the ghosts and duplicates that
> renaming/moving files creates, preview them, and forget them for real — then force a rescan.

## 1. The problem being solved

When files are renamed or moved around (pretty names, re-organized folders), Jellyfin's library
database keeps the **old** entries. Symptoms:

- A movie or TV show appears **two or more times** in the library; only one entry plays,
  the others fail ("the path could not be found" / wrong-file errors).
- Scanning the library again does **not** remove the stale entries, because the scan only
  *adds/updates* items found on disk — it never forgets DB rows whose files disappeared.
- `metadata/library/<xx>/<item-id>/` folders (internal metadata, images) keep accumulating
  for items that no longer exist.
- After fixing files, the only "official" remedy is fiddling with DB tools or uninstalling
  libraries — too destructive for everyday use.

**Root cause:** stale `BaseItem` rows in the library DB whose `Path` no longer exists, plus
orphaned metadata folders keyed by those items' internal IDs.

## 2. Goals / non-goals

| Goal | Why |
| --- | --- |
| Detect duplicate Movie/Series/Episode entries (2+ rows pointing at the same content) | The "duplicated entries, only one works" symptom |
| Detect items whose on-disk path is missing (ghosts) | These are the root of the duplicates |
| Detect orphaned metadata folders/files under `metadata/library/` | Disk mess + stale images |
| **Preview + confirm** workflow (no auto-delete) | User explicitly chose this mode |
| "Forget selected + force rescan" one-click action | The "make it forget and rescan" ask |
| Path-change fixer: list ghosts with likely new candidates (same filename elsewhere) | Helps verify *which* duplicate is the stale one before deleting |

Non-goals (explicitly out of scope for v1):
- Auto-deletion without confirmation (config option reserved for later).
- Fixing **MergeVersions** groups — merged duplicate movie versions are a legitimate feature;
  the scanner flags them but marks them as "merged, probably intentional".
- Support for Jellyfin 10.11/12 (the csproj pins `10.10.*`; re-targeting = bump two package
  versions and TFM, see README).
- Direct DB file manipulation — everything goes through `ILibraryManager` public API only.

## 3. Architecture

```
┌──────────────────────────── Dashboard (web) ────────────────────────────┐
│  Web/messcleanup.html  (admin page under Dashboard → Plugins)           │
│  Configuration/configPage.html  (options)                               │
└──────────────┬───────────────────────────────────────────────────────────┘
               │ ApiClient → /MessCleanup/*  (auth: RequiresElevation)
┌──────────────▼───────────────────────────────────────────────────────────┐
│  Controllers/MessCleanupController : ControllerBase                      │
│  (Jellyfin auto-registers plugin assemblies as MVC application parts —  │
│   verified: ApiServiceCollectionExtensions.cs → AddApplicationPart)     │
└──────────────┬───────────────────────────────────────────────────────────┘
               │
┌──────────────▼───────────────────────────────────────────────────────────┐
│  Services (public Jellyfin API only)                                     │
│  ├─ DuplicateScanner        ILibraryManager.GetItemList → group by IDs  │
│  ├─ PathChangeScanner       LocationType.Offline / File.Exists check    │
│  ├─ OrphanedMetadataScanner IApplicationPaths.InternalMetadataPath walk  │
│  ├─ CleanupService          ILibraryManager.DeleteItem (DB only!)       │
│  └─ RescanService           ITaskManager.Execute(library-scan task)     │
└───────────────────────────────────────────────────────────────────────────┘
```

Registered via `IPluginServiceRegistrator` (DI), triggered by the admin page buttons or the
config page. No background service in v1 — everything is on-demand.

## 4. Detection strategies (the meat)

### 4.1 Duplicates (`DuplicateScanner`)
1. Pull all items of a configurable set of kinds (default: Movie, Series, Episode) with
   `ILibraryManager.GetItemList(new InternalItemsQuery { IncludeItemTypes = ..., Recursive = true })`.
2. Group candidates three ways and report every non-trivial group:
   - **Provider-ID match**: same TMDB/IMDb/TVDb id (`BaseItem.ProviderIds`) but different
     internal item — the strongest signal.
   - **Name + year match**: identical `Name` and `ProductionYear` (case-insensitive) —
     catches items whose IDs were never fetched.
   - **Episode key match** (episodes only): series + season + episode number.
3. Classify each group:
   - `GhostSuspect` — exactly one member has a *live* path and ≥1 member is offline/missing
     → the classic "one works, the rest don't" case; suggest deleting the offline members.
   - `MergedVersions` — members are actually merged (Jellyfin merges alternate versions of
     movies into one display item) → labeled, not flagged as a problem by default.
   - `Ambiguous` — duplicates where all paths exist → only reported, deletion allowed but
     visually de-emphasized.

### 4.2 Path-change ghosts (`PathChangeScanner`)
1. Iterate all library items with physical paths; a ghost is `LocationType == Offline`
   **or** `!File.Exists(item.Path)`.
2. For each ghost, look for a **re-link candidate**: a live item in the same library whose
   file name matches the ghost's old file name (or whose provider IDs match). This answers
   "did my pretty-renamed file already get picked up correctly?"
3. Output: ghost item → { old path, owning library, candidate item + candidate path }.
   If no candidate exists yet, the row says "no candidate yet — rescan after renaming".

### 4.3 Orphaned metadata (`OrphanedMetadataScanner`)
1. Walk `<InternalMetadataPath>/library/` — Jellyfin stores per-item metadata under
   `library/<first-2-chars-of-id>/<item-id>/`.
2. A directory whose name parses as a `Guid` and for which
   `ILibraryManager.GetItemById(guid)` returns **null** is orphaned → deletable.
3. Known-provider image caches (`library/xx/tmdb-…`, `tvdb-…` etc.) are listed separately
   as "review only" (they are shared caches, not per-item).

### 4.4 Force forget & rescan (`CleanupService` + `RescanService`)
1. **Forget**: `ILibraryManager.DeleteItem(item, new DeleteOptions { DeleteFileLocation = false }, null, false)`
   — DB row removed, **file on disk untouched** (critical: DeleteFileLocation=false).
2. **Delete orphaned metadata**: filesystem delete of the confirmed orphan directories only.
3. **Force rescan**: locate the built-in "Scan Media Library" task among
   `ITaskManager.ScheduledTasks` (by type name `RefreshLibraryTask`, falling back to the
   localized name "Scan media library") and `Execute(worker, new TaskOptions())`.
4. Optional per-library rescan (v1.1): re-run `Folder.ValidateChildren` on the affected
   library folders only — faster than a full scan for big libraries.

## 5. API surface (plugin REST endpoints)

All under `[Route("MessCleanup")]`, `[Authorize(Policy = "RequiresElevation")]`:

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/MessCleanup/Duplicates` | duplicate groups (report JSON) |
| GET | `/MessCleanup/Ghosts` | offline/missing-path items + relink candidates |
| GET | `/MessCleanup/Orphans` | orphaned metadata dirs |
| POST | `/MessCleanup/ForgetItems` | body: `{ ids: [guid] }` → delete DB rows only |
| POST | `/MessCleanup/DeleteOrphans` | body: `{ paths: [string] }` → delete orphan metadata dirs |
| POST | `/MessCleanup/Rescan` | kick the built-in library-scan task, returns task id |
| GET | `/MessCleanup/ScanStatus` | is a library scan currently running? |

## 6. Safety rules (hard-coded)

1. **Never** delete a media file — `DeleteFileLocation` is always `false` in v1 code.
2. Nothing destructive happens without a POST carrying explicit item IDs that the user
   previewed in the UI (preview → confirm design).
3. Ghost detection requires the path to be missing; a live file can never be auto-classified
   as ghost.
4. Orphan metadata deletion requires the item GUID to *not* exist in the DB **at scan time
   and at delete time** (re-checked right before delete).
5. Every action returns a structured report the UI shows before/after.

## 7. Milestones

- **M0 (this scaffold)** — plugin shell compiles: Plugin, config page, admin page, controller
  with scan endpoints returning empty reports; all five services stubbed with the real
  signatures above.
- **M1 — scanners**: implement 4.1–4.3 for real; unit-testable pure functions
  (grouping/classification logic separated from I/O).
- **M2 — actions**: ForgetItems / DeleteOrphans / Rescan wired to the UI with per-row
  checkboxes and a confirmation dialog.
- **M3 — polish**: multi-library config (kinds to scan), localization strings, CI build
  (jellyfin-plugin-badges / plugin-repo artifact), release `abp` package.

## 8. Risks / known unknowns

- `DeleteItem` fires item-removed notifications and touches play-state/playlist references;
  first release should be tested on a **copy** of the production data directory.
- Episode-level duplicates are the noisiest group (renamed season folders produce many
  ghosts) — the UI groups them under their series to keep the list readable.
- If the user renamed *before* a scan, the new file may not be in the DB yet; the ghost
  list will show "no candidate yet" and the right order is: fix files → run rescan →
  run duplicate scan → forget leftovers.
- Jellyfin 12 recompiled plugin ecosystem: keep `10.10.*` pinned but isolate versions in
  `Directory.Build.props` for one-line re-targeting.
