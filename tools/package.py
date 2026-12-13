"""
Pack the Release build into an installable .streamDeckPlugin (a zip of the .sdPlugin folder).

  python -I tools/package.py            -> dist/com.scplus.starcitizen.streamDeckPlugin

Build first:
  MSBuild starcitizen.sln -restore -p:RestorePackagesConfig=true -p:Configuration=Release
"""
import os
import sys
import zipfile

PLUGIN = "com.scplus.starcitizen.sdPlugin"
# runtime caches / logs the plugin writes next to itself - never ship them
SKIP_EXT = {".scj", ".log", ".csv", ".bak", ".pdb"}
SKIP_FILES = {"defaultProfile.xml"}


def long_path(p):
    p = os.path.abspath(p)
    return "\\\\?\\" + p if os.name == "nt" and not p.startswith("\\\\?\\") else p


def main():
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
    src = os.path.join(root, "starcitizen", "bin", "Release", PLUGIN)
    if not os.path.isdir(long_path(src)):
        sys.exit("Build output not found: " + src)

    dist = os.path.join(root, "dist")
    os.makedirs(long_path(dist), exist_ok=True)
    out = os.path.join(dist, PLUGIN.replace(".sdPlugin", ".streamDeckPlugin"))

    count = 0
    with zipfile.ZipFile(long_path(out), "w", zipfile.ZIP_DEFLATED) as z:
        for folder, _, files in os.walk(long_path(src)):
            for f in files:
                if os.path.splitext(f)[1].lower() in SKIP_EXT or f in SKIP_FILES:
                    continue
                full = os.path.join(folder, f)
                rel = os.path.relpath(full, long_path(src)).replace("\\", "/")
                z.write(full, PLUGIN + "/" + rel)
                count += 1
    print(f"{out}  ({count} files, {os.path.getsize(long_path(out)) // 1024} KB)")


if __name__ == "__main__":
    main()
