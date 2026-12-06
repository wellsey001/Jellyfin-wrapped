"""Adds a release to the Jellyfin plugin repository manifest (manifest.json)."""
import json
import os
import sys
from datetime import datetime, timezone

GUID = "c5882123-52b0-48a1-9601-71c8faed3e87"
TARGET_ABI = "12.0.0.0"


def main() -> None:
    path, version, url, md5, tag = sys.argv[1:6]

    manifest = []
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            manifest = json.load(f)

    plugin = next((p for p in manifest if p.get("guid") == GUID), None)
    if plugin is None:
        plugin = {
            "guid": GUID,
            "name": "Wrapped",
            "description": "Spotify Wrapped-style yearly recap for every Jellyfin user.",
            "overview": "Your year on the telly: top shows, films, genres, artists, streaks and a server leaderboard.",
            "owner": "wellsey001",
            "category": "General",
            "versions": [],
        }
        manifest.append(plugin)

    plugin["versions"] = [v for v in plugin["versions"] if v.get("version") != version]
    plugin["versions"].insert(0, {
        "version": version,
        "changelog": f"Release {tag}",
        "targetAbi": TARGET_ABI,
        "sourceUrl": url,
        "checksum": md5,
        "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    })

    with open(path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")


if __name__ == "__main__":
    main()
