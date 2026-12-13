# Star Citizen Plus – Stream Deck plugin

Set up Star Citizen keys on your Stream Deck in seconds: pick an action and the key gets a matching icon. If the action has no keyboard key yet, the plugin can create one for you.

<img src="docs/screenshot.png" width="370" alt="Settings panel: searching 'shields raise' lists the shield actions, each with its icon; the selected action has no key yet, so 'Generate safe key binding' and 'Set my own key' are offered">

## Features

- **Icons included.** About 85 % of keyboard-bound actions get a fitting icon from the SCK3 set by KVT KORP automatically. You can still choose any of the 811 icons, in any colour (white by default).
- **Find actions fast.** Search all 750+ actions by name, category or key, or browse the icons and see which actions each one fits.
- **Safe key bindings.** If an action has no keyboard key, *Generate safe key binding* picks a free combo like **Right Ctrl + Right Shift + F3** that you won't press by accident. You can also press your own combination with *Set my own key*.
- **Works with the SCK3 profiles.** Converted SCK3 profiles for the MK1/MK2 are included.

## Install

1. Download [`com.scplus.starcitizen.streamDeckPlugin`](dist/com.scplus.starcitizen.streamDeckPlugin) from the [`dist`](dist) folder and double-click it.
2. In Stream Deck, drag **Star Citizen Plus → Static Button** onto a key.
3. Search for an action in the settings panel and click it. Done.

It can be installed alongside the original Star Citizen plugin.

**SCK3 profiles:** double-click a file in [`dist/profiles`](dist/profiles) to import it.

## Good to know

- **Only keyboard keys work.** Stream Deck sends key presses, so actions bound only to a joystick or mouse need a keyboard key. Use *Generate* or *Set my own key* for those.
- **Your bindings are safe.**
  - The plugin only changes `actionmaps.xml` when you click *Generate*, *Set my own key* or *Remove key*.
  - It makes a backup first (`actionmaps.xml.scplus-*.bak`).
  - It never changes keys you set in the game.
  - *Remove key* undoes a key the plugin added.
- **If the game is running,** a new key is saved automatically once you close Star Citizen, because the game overwrites the file when it exits.
- **Right Alt is never used,** because on many keyboard layouts it is AltGr.
- **Changes in the game appear by themselves:** the plugin picks up key binding changes automatically.

## Building from source

Requires Visual Studio 2022+ (.NET Framework 4.8) and Python.

```
MSBuild starcitizen.sln -restore -p:RestorePackagesConfig=true -p:Configuration=Release
python -I tools/package.py
```

To update the icons from a newer SCK3 pack (needs ImageMagick), run `tools/import_kvt_pack.py "<SCK3 folder>"`, then `tools/icon_rules.py`. The comments in each script explain what it does.

## Credits

- Based on [mhwlng/streamdeck-starcitizen](https://github.com/mhwlng/streamdeck-starcitizen) – MIT (`LICENSE`, `README-upstream.md`)
- Icons and profiles: SCK3 by Kornelius Von Tastik / KVT KORP – MIT (`Icons-LICENSE-SCK3.txt`)

Unofficial fan-made tool, not affiliated with Cloud Imperium Games. Star Citizen® is a registered trademark of Cloud Imperium Rights LLC.
