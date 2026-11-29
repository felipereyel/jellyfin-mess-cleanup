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

### Option A — GitLab CI/CD + Pages (recommended: no server file access needed)

The repo ships a `.gitlab-ci.yml` that turns the project into a self-hosting plugin
repository. One-time setup, everything after that is automatic:

1. **Create the repo** — on gitlab.com: **New project → Create blank project**, name it
   `jellyfin-mess-cleanup`, visibility **Public** (GitLab Pages on the free tier requires
   a public project so Jellyfin can download the package).
2. **Push this folder**:

   ```bash
   cd jellyfin-mess-cleanup
   git init -b main
   git add -A
   git commit -m "Mess Cleanup plugin with CI/CD"
   git remote add origin https://gitlab.com/<YOU>/jellyfin-mess-cleanup.git
   git push -u origin main
   ```

   Pushing over HTTPS with 2FA enabled needs a Personal Access Token
   (`Settings → Access tokens → write_repository`) as the password.

3. **Let the pipeline run** (Build → Pipelines, ~2 min on shared runners):
   - `build` — `dotnet build` against `Jellyfin.Controller`/`Jellyfin.Model` `10.10.*`
     (pinned in `Directory.Build.props`).
   - `pages` — packages the DLL as `Jellyfin.Plugin.MessCleanup.abp`, computes the MD5
     checksum, generates `manifest.json` + `index.html` and publishes them on
     **GitLab Pages**.
   - `release-package` — on a `v*` tag only, also uploads the `.abp` as a versioned
     generic package.
4. **Copy the repository URL** — Deploy → Pages, or read it from the `pages` job log:
   `https://<YOU>.gitlab.io/jellyfin-mess-cleanup/manifest.json`
5. **Install in Jellyfin** — Dashboard → Plugins → Repositories → **(+)**, paste the URL,
   open **Catalog**, install "Mess Cleanup", restart Jellyfin when prompted.

From then on: every push to the default branch republishes the manifest; bump
`PLUGIN_VERSION` in `.gitlab-ci.yml` and Jellyfin's "Check for plugin updates" will
offer the new build (versions are validated against the manifest MD5 checksum).
To re-target another Jellyfin release, change `JellyfinVersion` in
`Directory.Build.props` and `TARGET_ABI` in `scripts/make_catalog.py`.

To regenerate the catalog files locally instead (same script the CI uses):

```bash
dotnet build -c Release src/Jellyfin.Plugin.MessCleanup
python3 scripts/make_catalog.py --out dist \
    --base-url "https://<YOU>.gitlab.io/jellyfin-mess-cleanup" \
    --source-url "https://gitlab.com/<YOU>/jellyfin-mess-cleanup"
```

### Option B — manual copy (requires shell/file access)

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
