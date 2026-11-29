# Jellyfin Mess Cleanup

A Jellyfin 10.10.x admin plugin to **"cleanup your mess"**: after you rename or move media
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

The version of `Jellyfin.Controller` / `Jellyfin.Model` **must match your server version**
or the plugin shows as "Not Supported". It is pinned in `Directory.Build.props`
(`10.10.*`). To re-target (e.g. 10.11 or 12.x): change that line and the `TargetFramework`
in the csproj (`net8.0` for 10.10/10.11, per the Jellyfin release notes).

## Install

### Option A — GitHub Actions + Releases (already configured for this repo)

The repo ships a GitHub Actions pipeline (`.github/workflows/release.yml`) that makes the
repository its own Jellyfin plugin catalog. **No server file access needed.**

**One-time install** (already done for `felipereyel/jellyfin-mess-cleanup`):

1. In Jellyfin: **Dashboard → Plugins → Repositories → (+)** and add:
   `https://raw.githubusercontent.com/felipereyel/jellyfin-mess-cleanup/main/dist/manifest.json`
2. Open the **Catalog**, install "Mess Cleanup", restart Jellyfin when prompted.

The server verifies the download against the manifest MD5 `checksum` and `targetAbi`
(`10.10.0`) before installing.

**Shipping a new version** — just tag; the pipeline does the rest:

```bash
git tag v1.0.0.1
git push origin v1.0.0.1
```

The workflow builds the DLL (version taken from the tag), attaches the `.abp` to a GitHub
Release, regenerates `dist/manifest.json` with the new checksum/`zipUrl` and commits it
back to `main`. The manifest URL stays the same forever, so Jellyfin's
"Check for plugin updates" picks up every release automatically.

**Using from your own fork** — update the coordinates in
`.github/workflows/release.yml` (`raw.githubusercontent.com/<YOU>/<REPO>/main/dist`) and
in the `--zip-url` release path, then push a `v*` tag.

### Option B — GitLab CI/CD + Pages (alternative host)

The repo also ships `.gitlab-ci.yml` with the same flow: push to a GitLab project and the
`pages` job publishes `manifest.json` + the `.abp` on GitLab Pages. Paste
`https://<YOU>.gitlab.io/jellyfin-mess-cleanup/manifest.json` into Jellyfin's Repositories.
Bump `PLUGIN_VERSION` in `.gitlab-ci.yml` on each release.

### Option C — manual copy (requires shell/file access)

Copy `bin/Release/net8.0/Jellyfin.Plugin.MessCleanup.dll` to:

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
