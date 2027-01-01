<img width="480" height="320" alt="HomesteadGlow_ModDB_480x320" src="https://github.com/user-attachments/assets/39fcaace-8ab2-4f3f-827b-460d3bc267b8" />

# HomesteadGlow — Decorative Lights

Customizable animated decorative lights for Vintage Story.

**Version:** 0.4.2 · **Mod ID:** `homesteadglow` · **Game:** 1.22.7 / 1.23.0-rc.1 (tested)

HomesteadGlow lets you decorate trees, roofs, fences, windows, doors, ceilings, edges and suspended strings without replacing the underlying blocks.

## Features

- Seven craftable light items, each producing 16 lights.
- Live previews, adjustable density, bulb designs, mixed shapes and sizes, custom colour combinations and animation patterns.
- Optional 2D and 3D cables, configurable hanging lights, and strings with up to 16 anchor points, individual section sag and automatic local corner wrapping.
- Local glow effects, light trails, radial shafts and adjustable native god-ray contribution.
- Editable presets, synchronization groups, and a rebindable edit/locate shortcut.
- Independent client-side technical settings for visibility, detail, effects and rendering budgets, with Auto and Reset.
- An English and German in-game handbook with clickable crafting recipes.
- No per-bulb terrain lighting updates or chunk loading caused by the decoration renderer.

## Installation and first steps

1. Download the **installable mod ZIP** for your game version or build it using the instructions below. The source archive itself is not an installable mod.
2. Place the mod ZIP in your Vintage Story Mods folder. In multiplayer, use the same release on the server and all clients.
3. Open the in-game handbook, choose **Guides** and search for **HomesteadGlow**.
4. Craft the appropriate lights, hold them and right-click a compatible surface. Use **Ctrl + Shift + L** to edit or locate existing decorations.

See the [complete player guide](docs/USER-GUIDE.md) for all seven items, string placement, editing, controls and upgrading from the former mod ID.

## Build from source

Install the .NET 10 SDK and use your own compatible Vintage Story installation. No game DLLs are distributed here.

```sh
dotnet build HomesteadGlow.csproj -c Release -p:VintageStoryPath="/path/to/Vintagestory"
python scripts/package.py --game-path "/path/to/Vintagestory"
```

The packaging script produces `dist/HomesteadGlow_0.4.2.zip`.

- [Build instructions and verification](BUILD.md)
- [Release changelog](CHANGELOG.md)
- [Verification results and known limitations](TEST-RESULTS.md)
- [Contributing and reporting issues](CONTRIBUTING.md)

## License

HomesteadGlow's original source and original mod assets are released under the GNU General Public License, version 3 only (GPL-3.0-only). See [LICENSE](LICENSE).

The game, its SDK assemblies and external dependencies are not included in this repository or licensed by this project. A compatible licensed copy of Vintage Story is required to build and use the mod.

AI-assisted development was used in creating and maintaining this project.
