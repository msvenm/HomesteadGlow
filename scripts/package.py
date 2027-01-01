#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Build a distributable HomesteadGlow mod ZIP from a local game installation."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-path", default=os.environ.get("VINTAGE_STORY_PATH"),
                        help="Vintage Story installation directory")
    parser.add_argument("--dotnet", default="dotnet", help="Path to dotnet SDK executable")
    args = parser.parse_args()
    if not args.game_path:
        parser.error("Pass --game-path or set VINTAGE_STORY_PATH.")
    game = Path(args.game_path).expanduser().resolve()
    for assembly in ("VintagestoryAPI.dll", "VintagestoryLib.dll",
                     "Lib/protobuf-net.dll", "Lib/Newtonsoft.Json.dll"):
        if not (game / assembly).is_file():
            parser.error(f"Missing game dependency: {game / assembly}")
    meta = json.loads((ROOT / "modinfo.json").read_text(encoding="utf-8"))
    subprocess.run([args.dotnet, "build", "HomesteadGlow.csproj", "-c", "Release",
                    f"-p:VintageStoryPath={game}"], cwd=ROOT, check=True)
    dll = ROOT / "bin/Release/net10.0/HomesteadGlow.dll"
    target = ROOT / "dist" / f"HomesteadGlow_{meta['version']}.zip"
    target.parent.mkdir(exist_ok=True)
    temp = target.with_suffix(".zip.tmp")
    try:
        with zipfile.ZipFile(temp, "w", compression=zipfile.ZIP_DEFLATED) as archive:
            archive.write(dll, dll.name)
            for name in ("modinfo.json", "LICENSE", "CHANGELOG.md", "TEST-RESULTS.md"):
                archive.write(ROOT / name, name)
            archive.write(ROOT / "docs/USER-GUIDE.md", "README.md")
            for asset in sorted((ROOT / "assets").rglob("*")):
                if asset.is_file() and not any(p.startswith(".") for p in asset.relative_to(ROOT).parts):
                    archive.write(asset, asset.relative_to(ROOT).as_posix())
        with zipfile.ZipFile(temp) as archive:
            if archive.testzip() is not None:
                raise RuntimeError("Mod ZIP failed integrity check")
        temp.replace(target)
    finally:
        if temp.exists():
            temp.unlink()
    print(f"Packaged: {target}")


if __name__ == "__main__":
    main()
