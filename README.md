# Jellyfin Mess Cleanup

A Jellyfin 10.11.x admin plugin to **"cleanup your mess"**: after you rename or move media
files around, Jellyfin keeps stale library entries — duplicated movies/shows where only one
plays, ghost entries pointing at old paths, and orphaned metadata folders. This plugin finds
them, lets you review and confirm, then **forgets** them (database only — media files are
never deleted) and **forces a library rescan**.

See [PLAN.md](PLAN.md) for the full design.

## What it does (Dashboard → Plugins → Mess Cleanup)

1. **Run full scan** — builds one report with three lists:
   - **Duplicate groups**: same TMDB/TVDb/IMDb id, same name+year, or same episode slot
     appearing multiple times. Groups are classified: *ghost suspect* (some entries offline),
     *merged versions* (Merge-Versions, ignored by default), *ambiguous*.
   - **Ghosts / path changes**: items whose file no longer exists, each with a likely
     replacement candidate (same provider ids / same file name / same name+year).
   - **Orphaned metadata**: folders under `<server data>/metadata/library/xx/<item-id>/`
     whose item no longer exists.
2. **Forget selected** — removes the chosen items from the library DB
   (`ILibraryManager.DeleteItem` with `DeleteFileLocation = false`).
3. **Delete selected orphan metadata** — filesystem delete, re-checked against the DB right
   before each delete.
4. **Force "Scan Media Library" now** — starts the built-in library scan task.

The recommended cleanup loop after a big rename session:

> rename/move files → **Force rescan** → **Run full scan** → review ghost suspects →
> **Forget** the offline entries → orphan scan → **Delete** orphaned metadata → done.

## Build

Requirements: .NET SDK 8.0 (or 9.0 with a matching TFM) and NuGet access.

```bash
cd src/Jellyfin.Plugin.MessCleanup
dotnet build -c Release
```

The plugin is built against `Jellyfin.Controller` / `Jellyfin.Model` **10.11.0** with
TFM `net9.0` (Jellyfin 10.11.x servers). Note: NuGet has no `10.11.1` package (Jellyfin
skipped it) — `10.11.0` is ABI-compatible with 10.11.1+ servers. The `targetAbi` in the
manifest is `10.11.1`. To re-target (e.g. 10.10.x: `10.10.*` + `net8.0`): change
`JellyfinVersion` in `Directory.Build.props` and the `TargetFramework` in the csproj.

Jellyfin 10.11+ also requires the release asset to be a **`.zip`** (`.abp` is rejected
with "Only zip packages are supported") and downloads the manifest's `sourceUrl`
directly — `scripts/make_catalog.py` handles all of this.

## Install

### Option A — GitHub Actions + central manifest repo (already configured)

The release pipeline (`.github/workflows/release.yml`) builds the plugin on a `v*` tag and
attaches the `.zip` to a GitHub Release. The **catalog manifest lives in a separate
repository**, [`felipereyel/jellyfin-manifest`](https://github.com/felipereyel/jellyfin-manifest),
whose sync workflow watches this repo's releases and updates the manifest automatically —
so the manifest repo can host several plugins under one catalog URL.

**One-time install:**

1. In Jellyfin: **Dashboard → Plugins → Repositories → (+)** and add:
   `https://raw.githubusercontent.com/felipereyel/jellyfin-manifest/main/manifest.json`
2. Open the **Catalog**, install "Mess Cleanup", restart Jellyfin when prompted.

The server verifies the download against the manifest MD5 `checksum` and `targetAbi`
(`10.11.1`) before installing.

**Shipping a new version** — just tag; everything else is automatic (release asset +
manifest entry, synced within ~10 minutes):

```bash
git tag v1.1.0.1
git push origin v1.1.0.1
```

**Using from your own fork** — update the coordinates in
`.github/workflows/release.yml` (`--zip-url` release path), and in `jellyfin-manifest`
point `plugins.json` at your fork.

### Option B — GitLab CI/CD + Pages (alternative host)

The repo also ships `.gitlab-ci.yml`: push to a GitLab project and the
`pages` job publishes a self-contained `manifest.json` + `.zip` on GitLab Pages. Paste
`https://<YOU>.gitlab.io/jellyfin-mess-cleanup/manifest.json` into Jellyfin's Repositories.
Bump `PLUGIN_VERSION` in `.gitlab-ci.yml` on each release.

### Option C — manual copy (requires shell/file access)

Copy `bin/Release/net9.0/Jellyfin.Plugin.MessCleanup.dll` to:

```
<jellyfin-data>/plugins/MessCleanup/
```

Restart Jellyfin, enable the plugin under Dashboard → Plugins, then open
Dashboard → Plugins → **Mess Cleanup**.

Everything requires admin rights (`RequiresElevation` policy).

## Safety notes

- v1 **never** deletes media files: forget = database row removal only. There is a config
  switch ("DANGEROUS: also delete files") that defaults to off — leave it off.
- Nothing destructive runs without an explicit POST of the IDs you checked in the preview UI.
- Orphan metadata deletion re-verifies the item is still missing from the DB immediately
  before each delete.
- Test first on a copy of your server's data directory if you have a big library.

## Layout

```
src/Jellyfin.Plugin.MessCleanup/
├── Plugin.cs                        entry point, registers the two web pages
├── PluginServiceRegistration.cs     DI registration (IPluginServiceRegistrator)
├── Configuration/configPage.html    options page
├── Web/messcleanup.html             main admin page (scan/preview/actions)
├── Controllers/MessCleanupController.cs   REST: /MessCleanup/*
├── Models/ScanModels.cs             report/DTO records
└── Services/
    ├── DuplicateScanner.cs          duplicate group detection + classification
    ├── PathChangeScanner.cs         ghost detection + replacement candidates
    ├── OrphanedMetadataScanner.cs   orphan metadata scan/delete
    └── CleanupService.cs            forget items + trigger built-in library scan
```
