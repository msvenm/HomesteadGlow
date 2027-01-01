# HomesteadGlow 0.4.2 — verification

## Builds and tests
- Production assembly built against Vintage Story 1.22.7; separate source build against 1.23.0-rc.1. Both completed without warnings or errors.
- Core tests passed on both versions. A spatial index holding 600 decorations returns the nearest 512, and the 512-record snapshot round-trips exactly. Distinct 64, 256 and 512 client budgets are supported. A deliberately oversized 512 × 256-bulb snapshot stops at 478,743 bytes with 202 complete nearest records. Oversized, duplicate, malformed and trailing-data packets are rejected. Default (64), Auto (48), 16,384 maximum bulbs, shaft budgets and format-15 saves are unchanged.
- All existing placement, material economy, mixed-bulb selection, older save migration, ray/animation, cable routing, and editor lease tests passed.
- Native handbook tests passed for both languages and both game versions. Static UI tests passed, including increased Technical slider range, client resync wiring, per-player server budget, and incremental host index wiring.
- Item type, recipe and shader assets are byte-for-byte unchanged against 0.4.1.
- The nearby response uses the existing record codec; only the network channel/request changed. Server and client must use the same release.

## Actual RC1 dedicated server
The 1.22.7 production assembly loaded a disposable copy of the preceding 0.4.1 RC1 test world. All ten existing records retained exact settings, geometry, payments and routes. All seven original numeric item IDs and serialized inventories resolved; all seven crafting outputs resolved to 16. The actual server runtime also successfully round-tripped a synthetic 512-decoration nearby snapshot without modifying the saved registry. Arch support/collision checks, 48 trunk-wrap cases, preview surface compatibility and long editing sessions passed.

## Limitations
A graphical client playtest and a real connected multiplayer session at 512 decorations have not been performed. Actual visible count may be below 512 due to loaded terrain, visibility, independent bulb/shaft budgets, and the 480 KB nearby snapshot cap. Higher limits can increase client draw calls and server synchronization cost. Mesh upload and validation remain bounded, and no new chunk loads or terrain light updates are requested. The world-wide storage cap of 2,048 decorations is unchanged.

## Public source repository verification
- All production C# files, assets and modinfo.json are identical to the released 0.4.2 source.
- The portable build configuration successfully compiled the production project against both game installations with zero warnings and errors.
- Core tests and native handbook tests passed against both game versions. The existing nullable-value compiler warning (CS8629) in the core test harness remains; it does not affect the production DLL.
- All four static check scripts passed. The packaging script produced an integrity-checked ZIP containing all original assets, mod metadata, documentation, GPL license and only the production DLL.
- New GitHub static-check workflow is provided but has not yet been executed on GitHub.
- The original dedicated server results above are from release verification; the server fixture was not rerun or included in the public source archive.
