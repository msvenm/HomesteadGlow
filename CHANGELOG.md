# Changelog

## 0.4.2 — changes since 0.3.16

### Technical settings
- Added a dedicated Technical tab to every decoration editor and to Mod Settings.
- Independent visibility distance (32–256 blocks), detail, cable and shaft ranges, native god-ray contribution range, fade width and rendering budgets.
- Automatic level of detail, a balanced Auto profile and Reset defaults.
- Raised the maximum nearby decoration budget to 512 per client (previous default of 64 is retained).
- Server responses honor each client's selected budget and keep nearby snapshots below 480 KB. Dense scenes may hit the packet or independent bulb budget first.

### Bulb customization
- Added mixed bulb designs with individually selectable Classic cube, Round, Oval and Candle shapes.
- Expanded bulb size variation to 0–200%, independent of bulb shape and size.
- Deterministic variation preserves bulb positions and consumes no additional materials.
- Existing mixed designs, single designs and saved placements remain intact.

### Compatibility and performance
- Version 0.4.2 retains the seven existing item IDs, recipes, registry key and saved decoration format from 0.4.1.
- Network protocol v19 requires the same mod release on server and clients.
- Bounded discovery, visibility, mesh and packet processing; no terrain light recalculation or forced chunk loading.
- Builds and verification against Vintage Story 1.22.7 and 1.23.0-rc.1; see TEST-RESULTS.md for limitations.
