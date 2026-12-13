"""
Convert Stream Deck profiles made for mhwlng's Star Citizen plugin (e.g. the SCK3
profiles by KVT KORP) so their buttons use Star Citizen Plus instead.

  python -I tools/convert_profile.py <in.streamDeckProfile> [<out.streamDeckProfile>]

Only the action ids are rewritten (com.mhwlng.starcitizen.* -> com.scplus.starcitizen.*).
The button images and the "function" settings stay as they are, so every button keeps
its icon and gains the binding generator for actions without a keyboard key.
"""
import os
import sys
import zipfile

OLD, NEW = "com.mhwlng.starcitizen.", "com.scplus.starcitizen."


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    src = sys.argv[1]
    base, ext = os.path.splitext(src)
    dst = sys.argv[2] if len(sys.argv) > 2 else base + "_scplus" + ext

    changed = 0
    with zipfile.ZipFile(src) as zin, zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED) as zout:
        for item in zin.infolist():
            data = zin.read(item.filename)
            if item.filename.endswith("manifest.json"):
                text = data.decode("utf-8-sig")
                changed += text.count(OLD)
                data = text.replace(OLD, NEW).encode("utf-8")
            zout.writestr(item, data)
    print(f"{dst}: {changed} buttons converted")


if __name__ == "__main__":
    main()
