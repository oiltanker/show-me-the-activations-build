"""Build, deploy and package Activation Warning Groups.

Usage:
    python build.py [--deploy] [--game-dir DIR] [--harmony-dir DIR]
                    [--modsettings-dir DIR] [--mod-dir DIR]

--deploy installs into the local Mods folder and writes the mod.io upload zip
(<mod folder>-<manifest version>.zip) next to this script.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import zipfile
from pathlib import Path

ASSEMBLY = "ActivationWarningGroups"
MOD_FOLDER = "show-me-the-activations"
PACKAGE_NAME = "show-me-the-activations"
VERSION_DIR = "version-1.1"
APP_ID = "1062090"
MANAGED_RELATIVE = (
    "Timberborn_Data/Managed",
    "Timberborn.app/Contents/Resources/Data/Managed",
)

MANIFEST = """{
  "Name": "Show Me the Activations",
  "Version": "1.0.0",
  "Id": "Oiltanker.ShowMeTheActivations",
  "MinimumGameVersion": "1.1.1",
  "Description": "Changes how dormant/timed activation warnings (Water Source, Water Seep, Badwater Source, Badwater Seep, Badtide Drain, Unstable Core) are grouped in the alert panel.\\n\\nThe vanilla game groups all warnings of the same building type and only shows the soonest countdown, hiding later ones until the earlier activates. This mod changes the grouping key.\\n\\nMode setting (Mod Settings > Show Me the Activations):\\n- Group by building type: one row per building type (water seep, badwater seep, unstable core, and so on). Each row shows the soonest countdown and the total count; click to cycle that type.\\n- Group by building type and start time (default): one row per building type and activation time; different countdowns stay visible.\\n- One row per building: every activator gets its own row.\\n- Merge all warnings: one row for everything, with a count. Click the row to cycle through every activating building, soonest first.\\n- Original game grouping: one row per building type, soonest countdown only.\\n\\nChanging the mode updates the alert panel immediately.",
  "RequiredMods": [
    {
      "Id": "Harmony",
      "MinimumVersion": "2.3.0"
    },
    {
      "Id": "eMka.ModSettings",
      "MinimumVersion": "1.1.1.0"
    }
  ]
}
"""


def find_dotnet():
    exe = "dotnet.exe" if os.name == "nt" else "dotnet"
    local = Path.home() / "dotnet-sdk" / exe
    if local.is_file():
        os.environ["DOTNET_ROOT"] = str(local.parent)
        os.environ["PATH"] = str(local.parent) + os.pathsep + os.environ.get("PATH", "")
        return str(local)
    found = shutil.which("dotnet")
    if found:
        return found
    raise SystemExit("dotnet not found (install .NET SDK 8 or set PATH)")


def steam_roots():
    roots = []
    for base in (os.environ.get("PROGRAMFILES(X86)"), os.environ.get("PROGRAMFILES")):
        if base:
            roots.append(Path(base) / "Steam")
    roots.append(Path("E:/SteamLibrary"))

    expanded = []
    for root in roots:
        if root not in expanded:
            expanded.append(root)
        vdf = root / "steamapps" / "libraryfolders.vdf"
        if vdf.is_file():
            text = vdf.read_text(encoding="utf-8", errors="ignore")
            for match in re.finditer(r'"path"\s+"([^"]+)"', text):
                path = Path(match.group(1).replace("\\\\", "\\"))
                if path not in expanded:
                    expanded.append(path)
    return expanded


def find_managed(game_dir):
    if game_dir:
        base = Path(game_dir)
        for candidate in (base, base / "Managed", *(base / rel for rel in MANAGED_RELATIVE)):
            if (candidate / "Timberborn.StatusSystem.dll").is_file():
                return candidate
        raise SystemExit(f"Managed folder not found under {base}")

    for root in steam_roots():
        for rel in MANAGED_RELATIVE:
            candidate = root / "steamapps" / "common" / "Timberborn" / rel
            if (candidate / "Timberborn.StatusSystem.dll").is_file():
                return candidate
    raise SystemExit("Timberborn install not found; pass --game-dir")


def find_harmony(explicit, managed, mods_dir):
    candidates = []
    if explicit:
        path = Path(explicit)
        candidates.append(path if path.is_file() else path / "0Harmony.dll")
    candidates.append(managed / "0Harmony.dll")
    for root in steam_roots():
        candidates.extend((root / "steamapps" / "workshop" / "content" / APP_ID).glob("*/0Harmony.dll"))
    candidates.extend(mods_dir.glob("*/0Harmony.dll"))
    candidates.extend(mods_dir.glob("*/*/0Harmony.dll"))

    for candidate in candidates:
        if candidate.is_file():
            return candidate.parent
    raise SystemExit("0Harmony.dll not found; pass --harmony-dir")


def find_modsettings(explicit, mods_dir):
    if explicit:
        path = Path(explicit)
        return path.parent if path.is_file() else path

    candidates = []
    for root in steam_roots():
        base = root / "steamapps" / "workshop" / "content" / APP_ID
        candidates.extend(base.glob("*/version-1.1/Scripts/ModSettings.Core.dll"))
        candidates.extend(base.glob("*/*/ModSettings.Core.dll"))
    candidates.extend(mods_dir.glob("*/version-1.1/Scripts/ModSettings.Core.dll"))
    candidates.extend(mods_dir.glob("*/*/ModSettings.Core.dll"))

    for candidate in candidates:
        if candidate.is_file():
            return candidate.parent
    raise SystemExit("ModSettings.Core.dll not found; pass --modsettings-dir")


def main():
    parser = argparse.ArgumentParser(description="Build Activation Warning Groups")
    parser.add_argument("--deploy", action="store_true", help="copy the DLL + manifest into the local mod folder")
    parser.add_argument("--game-dir", type=Path, help="Timberborn install, data, or Managed directory")
    parser.add_argument("--harmony-dir", type=Path, help="directory containing 0Harmony.dll")
    parser.add_argument("--modsettings-dir", type=Path, help="directory containing ModSettings.Core.dll")
    parser.add_argument("--mod-dir", type=Path, help="installed mod folder (default: ../show-me-the-activations)")
    args = parser.parse_args()

    repo = Path(__file__).resolve().parent
    mods_dir = repo.parent
    dotnet = find_dotnet()
    managed = find_managed(args.game_dir)
    harmony_dir = find_harmony(args.harmony_dir, managed, mods_dir)
    modsettings_dir = find_modsettings(args.modsettings_dir, mods_dir)

    print(f"game:        {managed}")
    print(f"harmony:     {harmony_dir}")
    print(f"modsettings: {modsettings_dir}")

    subprocess.run(
        [dotnet, "build", str(repo / f"{ASSEMBLY}.csproj"), "-c", "Release", "-v", "q",
         f"-p:GameDir={managed}", f"-p:HarmonyDir={harmony_dir}",
         f"-p:ModSettingsDir={modsettings_dir}"],
        check=True,
    )

    dll = repo / "bin" / "Release" / f"{ASSEMBLY}.dll"
    if not dll.is_file():
        raise SystemExit(f"missing build output: {dll}")
    print(f"built:       {dll}")

    if not args.deploy:
        return

    mod_dir = args.mod_dir or mods_dir / MOD_FOLDER
    version_dir = mod_dir / VERSION_DIR
    scripts = version_dir / "Scripts"
    scripts.mkdir(parents=True, exist_ok=True)

    shutil.copy2(dll, scripts / dll.name)
    (version_dir / "manifest.json").write_text(MANIFEST, encoding="utf-8")

    localizations = repo / "localizations"
    if localizations.is_dir():
        target = version_dir / "Localizations"
        target.mkdir(parents=True, exist_ok=True)
        for source in localizations.glob("*.csv"):
            shutil.copy2(source, target / source.name)

    stale_config = mod_dir / "config.json"  # pre-Mod-Settings builds used this
    if stale_config.exists():
        stale_config.unlink()

    status = repo / "STATUS.md"
    if status.is_file():
        shutil.copy2(status, mod_dir / "STATUS.md")
    stale_state = mod_dir / "STATE.md"
    if stale_state.exists():
        stale_state.unlink()

    for thumbnail in repo.glob("thumbnail.*"):
        shutil.copy2(thumbnail, mod_dir / thumbnail.name)

    print(f"deployed:    {scripts / dll.name}")

    version = json.load((version_dir / "manifest.json").open(encoding="utf-8"))["Version"]
    for pattern in (f"{MOD_FOLDER}-*.zip", f"{PACKAGE_NAME}-*.zip"):
        for stale_zip in repo.glob(pattern):
            stale_zip.unlink()
    zip_path = repo / f"{PACKAGE_NAME}-{version}.zip"

    excluded = {"workshop_data.json", "STATUS.md"}  # local/Steam/dev-only files
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as archive:
        for path in sorted(mod_dir.rglob("*")):
            if path.is_file() and path.name not in excluded:
                archive.write(path, path.relative_to(mod_dir))

    print(f"zip:         {zip_path} ({zip_path.stat().st_size} bytes)")
    for name in sorted(zipfile.ZipFile(zip_path).namelist()):
        print(f"  {name}")


if __name__ == "__main__":
    main()


