# Star Citizen Plus – Stream Deck plugin

A fork of [mhwlng/streamdeck-starcitizen](https://github.com/mhwlng/streamdeck-starcitizen) (MIT) that makes setting up a Star Citizen key much faster:

* **Every action comes with an icon.** Choose an action and the key gets a matching icon from the SCK3 icon set by KVT KORP (MIT). 248 actions use the icon KVT picked for them in the SCK3 profiles. The other actions get the closest name match, so about 85 % of all keyboard-bound actions have an icon.
* **More icons linked.** Besides the 248 SCK3 profile links, about 120 actions are linked by hand-checked rules (direction pads, power, targeting…), and the rest by name. About 85 % of keyboard-bound actions get an icon automatically.
* **Any icon, any colour.** Any action can use any of the 811 icons (*Appearance → See all icons*, with search). The plugin ships one white icon set and colours it at runtime: white by default, the 7 SCK3 colours or any custom colour. You can save your colour as the default for new keys.
* **Find the action.**
  * *Find action*: type to search all 753 actions by name, category, key or description. Each result shows its icon and whether it has a key binding.
  * *Find by icon*: browse the 811 icons, click one, and see which actions it fits (★ = KVT's own choice, % = name match).
* **Safe key bindings.** If an action has no keyboard key (unbound, or joystick only), click *Generate safe key binding*. The plugin picks a free combo such as **Right Ctrl + Right Shift + F3** that you will practically never press by accident, and writes it to `actionmaps.xml`:
  * A timestamped backup is written first (`actionmaps.xml.scplus-*.bak`, the last 10 are kept).
  * Right Alt is never used, because on DE/FR/… layouts it is AltGr.
  * Combos already used by any action are skipped. Base keys that are bound on their own are avoided, so a missed modifier can't trigger something else.
  * If Star Citizen is running, the binding is queued and written automatically after the game closes. The game rewrites `actionmaps.xml` on exit, so writing earlier would be lost.
  * *Remove key* undoes it exactly.
* **Or pick the key yourself.** *Set my own key* lets you press any combination. It warns if another action already uses it, if it's a single key without modifiers, or if it uses Right Alt (AltGr). It's saved the same way, and keys the plugin set can be changed or removed later. Keys you set in the game itself are never overwritten.
* **Fixes over upstream**
  * Actions whose names exist in the game's `global.ini` as `key,P=…` now show their real names (69 labels were raw `@ui_…` keys).
  * All `<rebind>` entries of an action are read, not only the first one. Before, a keyboard rebind listed after a joystick rebind was ignored.
  * A keyboard binding you removed in-game (`kb1_ `) now counts as unbound. Before, the old default key was still sent.
  * A key press on an action without a keyboard binding shows the Stream Deck alert instead of doing nothing.
  * `Zstd.Net.dll` is now copied to the build output (reading `Data.p4k` failed without it).

The upstream *Multi-Action* button was removed. The *Dial* button works the same as upstream.

## Install

1. Double-click `dist/com.scplus.starcitizen.streamDeckPlugin`.
2. Drag **Star Citizen Plus → Static Button** onto a key, then pick an action in the settings panel.

The plugin has its own id (`com.scplus.starcitizen`), so it can be installed next to the original plugin.

### Using the SCK3 profiles with this plugin
`dist/profiles/*_scplus.streamDeckProfile` are the SCK3 MK1/2 profiles converted to this plugin's action ids. Their images and assigned actions are unchanged. To convert other profiles:

```
python -I tools/convert_profile.py <profile.streamDeckProfile>
```

## Build

Requires Visual Studio 2022+ (MSBuild, .NET Framework 4.8) and, for the icon import only, ImageMagick and Python.

```
MSBuild starcitizen.sln -restore -p:RestorePackagesConfig=true -p:Configuration=Release
python -I tools/package.py
```

To update the icons from a newer SCK3 pack:

```
python -I tools/import_kvt_pack.py "<path to SCK3 folder>"
python -I tools/icon_rules.py [<a dumped actions.js>]
```

This copies the white icon set to `starcitizen/Icons` (resized to 144 px) and reads every `.streamDeckProfile` in the pack. It matches each button's image to the named icon by hash and writes the curated `function → icon` map (`Icons/icon_map.json` and `PropertyInspector/StarCitizen/icondata.js`).

`tools/icon_rules.py` holds hand-checked rules for actions the SCK3 profiles don't link, such as the 3×3 direction pads (yaw/pitch/roll, strafe, look), power max/min, target pins and cycling. It also blocks wrong name matches (e.g. "X Offset" → the X logo). It writes the rules into `icondata.js`; with a dumped `actions.js` it lists what each rule matches. Order of precedence in the panel: SCK3 profile link → rule → name match.

### Developer switches
Run these from a folder with a short path (Windows can't start programs from very long paths):

```
com.scplus.starcitizen.exe --dump                                   # read game files, write actions.js, print stats
com.scplus.starcitizen.exe --test-bind <copy of actionmaps.xml> <data dir> <map-action> [remove | set <combo>]
```

## Files written at runtime

| File | Purpose |
|---|---|
| `PropertyInspector/StarCitizen/actions.js` | searchable action list (regenerated whenever the key bindings change) |
| `%APPDATA%\StarCitizenPlus\generated_bindings.json` | bindings this plugin generated (for undo and the queue while the game is running) |
| `…\USER\Client\0\Profiles\default\actionmaps.xml` (+ `.scplus-*.bak`) | only when you click *Generate* / *Remove* |

## Credits

* Plugin base: mhwlng – MIT (`LICENSE`, `README-upstream.md`)
* Icons and profiles: SCK3 by Kornelius Von Tastik / KVT KORP – MIT (`Icons-LICENSE-SCK3.txt`)
