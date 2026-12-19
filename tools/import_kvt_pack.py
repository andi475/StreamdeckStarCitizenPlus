"""
Import an SCK3 icon pack (KVT KORP, MIT licensed) into the plugin.

  python -I tools/import_kvt_pack.py <path-to-SCK3-folder> [<plugin-project-dir>]

What it does
  1. Copies the WHITE icon set into  starcitizen/Icons/  (resized to 144x144,
     metadata stripped). The plugin tints these at runtime to any colour, so
     one set is enough.
  2. Opens every *.streamDeckProfile in the pack, reads each Star Citizen
     button ("function" setting = <actionmap>-<action>) and matches the button
     image to the named icon by content hash. The result is the curated map
     starcitizen/Icons/icon_map.json   { "<function>": ["icon.png", ...] }
  3. Writes starcitizen/PropertyInspector/StarCitizen/icondata.js so the
     property inspector can load the icon list + map without fetch().

Requires ImageMagick ("magick") on PATH.
"""
import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile
from collections import defaultdict

SKIP_PREFIXES = ("background", "logo")


# KVT file names that don't match the picture: new name by what the icon shows.
# The plugin keeps the old names working for buttons set up before the rename (IconRenderer.Renamed, static.js).
_CAP = "Flight-Power-Capacitor-Assignment-"
RENAMES = {}
for _old, _new in [("01-weapon_combined_increase_max", "weapons_increase"), ("02-engine_decrease", "engines_increase"),
                   ("03-shield_combined_increase_max", "shields_increase"), ("04-shield_decrease", "weapons_decrease"),
                   ("05-reset", "engines_decrease"), ("06-weapon_decrease", "shields_decrease"),
                   ("07-info", "weapons"), ("08-engine_combined_increase_max", "engines"), ("09-empty", "shields")]:
    for _sfx in ("", "_1"):
        RENAMES[_CAP + _old + _sfx + ".png"] = _CAP + _new + _sfx + ".png"


def renamed(name: str) -> str:
    return RENAMES.get(name, name)


def md5(data: bytes) -> str:
    return hashlib.md5(data).hexdigest()


def find_dirs(pack):
    icons_root = os.path.join(pack, "Icons")
    sets = {d.rsplit("_", 1)[-1].lower(): os.path.join(icons_root, d) for d in os.listdir(icons_root)}
    profiles = []
    for root, _, files in os.walk(pack):
        profiles += [os.path.join(root, f) for f in files if f.lower().endswith(".streamdeckprofile")]
    return sets, profiles


def keep_icon(name: str) -> bool:
    low = name.lower()
    return low.endswith(".png") and " copy" not in low and not low.startswith(SKIP_PREFIXES)


def build_hash_index(sets):
    """hash of every icon in every colour -> icon file name"""
    index = {}
    for folder in sets.values():
        for f in os.listdir(folder):
            if keep_icon(f):
                with open(os.path.join(folder, f), "rb") as fh:
                    index.setdefault(md5(fh.read()), f)
    return index


def scan_profiles(profiles, index):
    mapping = defaultdict(list)
    for prof in profiles:
        with zipfile.ZipFile(prof) as z:
            names = set(z.namelist())
            for n in names:
                if not n.endswith("manifest.json"):
                    continue
                try:
                    manifest = json.loads(z.read(n).decode("utf-8-sig"))
                except (ValueError, UnicodeDecodeError):
                    continue
                base = n[: -len("manifest.json")]
                for ctrl in manifest.get("Controllers") or []:
                    for action in (ctrl.get("Actions") or {}).values():
                        fn = (action.get("Settings") or {}).get("function")
                        if not fn:
                            continue
                        for st in action.get("States") or []:
                            img = st.get("Image")
                            if not img or base + img not in names:
                                continue
                            icon = index.get(md5(z.read(base + img)))
                            if icon and icon not in mapping[fn]:
                                mapping[fn].append(icon)
    return dict(sorted(mapping.items()))


def copy_icons(white_dir, out_dir):
    if os.path.isdir(out_dir):
        for f in os.listdir(out_dir):
            if f.endswith(".png"):
                os.remove(os.path.join(out_dir, f))
    os.makedirs(out_dir, exist_ok=True)
    icons = sorted(f for f in os.listdir(white_dir) if keep_icon(f))
    with tempfile.TemporaryDirectory() as tmp:
        for f in icons:
            shutil.copy(os.path.join(white_dir, f), os.path.join(tmp, f))
        # resize in place inside the (short) temp path - ImageMagick can't
        # handle paths longer than MAX_PATH, Python can.
        subprocess.run(
            ["magick", "mogrify", "-resize", "144x144", "-strip",
             "-define", "png:compression-level=9", "*.png"],
            cwd=tmp, check=True)
        for f in icons:
            shutil.copy(os.path.join(tmp, f), os.path.join(out_dir, renamed(f)))
    return sorted(renamed(f) for f in icons)


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    pack = sys.argv[1]
    project = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
    plugin = os.path.join(os.path.abspath(project), "starcitizen")

    sets, profiles = find_dirs(pack)
    if "white" not in sets:
        sys.exit("white icon set not found in " + pack)

    icons = copy_icons(sets["white"], os.path.join(plugin, "Icons"))
    mapping = scan_profiles(profiles, build_hash_index(sets))
    mapping = {k: [renamed(i) for i in v] for k, v in mapping.items()}
    mapping = {k: [i for i in v if i in icons] for k, v in mapping.items()}
    mapping = {k: v for k, v in mapping.items() if v}

    with open(os.path.join(plugin, "Icons", "icon_map.json"), "w", encoding="utf-8") as fh:
        json.dump(mapping, fh, indent=1)

    js = ("// generated by tools/import_kvt_pack.py - do not edit\n"
          "window.SC_ICONS = " + json.dumps(icons) + ";\n"
          "window.SC_ICON_MAP = " + json.dumps(mapping) + ";\n")
    with open(os.path.join(plugin, "PropertyInspector", "StarCitizen", "icondata.js"), "w", encoding="utf-8") as fh:
        fh.write(js)

    print(f"{len(icons)} icons copied, {len(mapping)} actions with a curated icon, {len(profiles)} profiles scanned")


if __name__ == "__main__":
    main()
