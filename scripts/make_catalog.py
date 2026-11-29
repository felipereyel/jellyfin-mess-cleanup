#!/usr/bin/env python3
"""Package the built plugin DLL as a Jellyfin catalog release.

Produces in --out (default dist/):
- Jellyfin.Plugin.MessCleanup.abp   zip containing the plugin DLL (what Jellyfin downloads)
- manifest.json                     repository manifest for Dashboard -> Plugins -> Repositories
- index.html                        simple landing page for GitLab Pages

Checksum algorithm verified against Jellyfin release-10.10.z InstallationManager:
MD5, hex, compared case-insensitively.

Usage:
  python3 scripts/make_catalog.py \
      --dll src/Jellyfin.Plugin.MessCleanup/bin/Release/net8.0/Jellyfin.Plugin.MessCleanup.dll \
      --out dist \
      --base-url "https://<namespace>.gitlab.io/<project>" \
      --source-url "https://gitlab.com/<namespace>/<project>" \
      [--version 1.0.0.0]

In CI the same script runs with $CI_PAGES_URL / $CI_PROJECT_URL / $PLUGIN_VERSION.
"""
import argparse
import hashlib
import json
import os
import zipfile
from datetime import datetime, timezone

PLUGIN_ID = "52eeffad-be80-41c7-a4c1-e5648c3555af"
PLUGIN_NAME = "Mess Cleanup"
TARGET_ABI = "10.10.0"
ABP_FILENAME = "Jellyfin.Plugin.MessCleanup.abp"
DEFAULT_VERSION = "1.0.0.0"
DEFAULT_DLL = os.path.join(
    "src", "Jellyfin.Plugin.MessCleanup", "bin", "Release", "net8.0",
    "Jellyfin.Plugin.MessCleanup.dll")

DESCRIPTION = (
    "Find duplicate/ghost library entries and orphaned metadata caused by renaming or "
    "moving media, forget them safely, and force a library rescan.")
CHANGELOG = (
    "First release: duplicate scan, ghost/path-change scan, orphaned metadata cleanup, "
    "force rescan.")

INDEX_HTML = """<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><title>Mess Cleanup - Jellyfin plugin repository</title>
<style>
body{{font-family:system-ui,sans-serif;max-width:640px;margin:3rem auto;padding:0 1rem;color:#222}}
code{{background:#f2f2f2;padding:.2em .4em;border-radius:4px;word-break:break-all}}
</style></head>
<body>
<h1>Mess Cleanup</h1>
<p>Jellyfin 10.10.x admin plugin: cleanup duplicates, ghost entries and orphaned metadata
after moving/renaming media, then force a library rescan.</p>
<h2>Install</h2>
<p>In Jellyfin: <strong>Dashboard &rarr; Plugins &rarr; Repositories &rarr; (+)</strong> and add:</p>
<p><code>{manifest_url}/manifest.json</code></p>
<p>Then open the <strong>Catalog</strong>, install "Mess Cleanup" and restart Jellyfin.</p>
<p><a href="manifest.json">manifest.json</a> &middot;
<a href="{abp_filename}">{abp_filename}</a> (v{version})</p>
</body></html>
"""


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--dll", default=DEFAULT_DLL, help="path to the built plugin DLL")
    ap.add_argument("--out", default="dist", help="output directory (Pages root)")
    ap.add_argument("--base-url", required=True,
                    help="public base URL hosting manifest.json (GitLab Pages dir or raw GitHub dir)")
    ap.add_argument("--zip-url", default="",
                    help="direct download URL of the .abp (default: <base-url>/<abp>; used when the "
                         "manifest is served from one place and the package from another, e.g. GitHub releases)")
    ap.add_argument("--source-url", default="",
                    help="project page URL (shown in the manifest; optional)")
    ap.add_argument("--version", default=DEFAULT_VERSION, help="plugin version string")
    args = ap.parse_args()

    base_url = args.base_url.rstrip("/")
    zip_url = args.zip_url or f"{base_url}/{ABP_FILENAME}"
    manifest_url = f"{base_url}/manifest.json"
    source_url = args.source_url or base_url

    if not os.path.isfile(args.dll):
        raise SystemExit(f"DLL not found: {args.dll} (build first: dotnet build -c Release)")
    os.makedirs(args.out, exist_ok=True)

    # 1. The .abp package: a plain zip of the plugin assembly.
    abp_path = os.path.join(args.out, ABP_FILENAME)
    with zipfile.ZipFile(abp_path, "w", zipfile.ZIP_DEFLATED) as zf:
        zf.write(args.dll, os.path.basename(args.dll))

    with open(abp_path, "rb") as f:
        checksum = hashlib.md5(f.read()).hexdigest()

    # 2. Repository manifest (array of PackageInfo, as the server deserializes it).
    manifest = [
        {
            "guid": PLUGIN_ID,
            "name": PLUGIN_NAME,
            "description": DESCRIPTION,
            "overview": "Cleanup duplicates, ghosts and orphaned metadata; force forget + rescan.",
            "owner": "felipereyel",
            "category": "General",
            "imageUrl": "",
            "versions": [
                {
                    "version": args.version,
                    "changelog": CHANGELOG,
                    "targetAbi": TARGET_ABI,
                    "sourceUrl": source_url,
                    "zipUrl": zip_url,
                    "checksum": checksum,
                    "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
                }
            ],
        }
    ]
    manifest_path = os.path.join(args.out, "manifest.json")
    with open(manifest_path, "w") as f:
        json.dump(manifest, f, indent=2)

    # 3. Landing page for the Pages root.
    index_path = os.path.join(args.out, "index.html")
    with open(index_path, "w") as f:
        f.write(INDEX_HTML.format(manifest_url=manifest_url,
                                  abp_filename=ABP_FILENAME,
                                  version=args.version))

    print("abp:", abp_path, os.path.getsize(abp_path), "bytes")
    print("md5 :", checksum)
    print("repository URL to paste into Jellyfin:", manifest_url)


if __name__ == "__main__":
    main()
