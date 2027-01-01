# HomesteadGlow — Decorative Lights 0.4.2

Standalone decoration mod for Vintage Story 1.22.7 and 1.23.0-rc.1. Mod ID: `homesteadglow`. Install the same version on the server and each client. No other decoration mod is required.

## In-game handbook guide

Open the game's handbook (default H, or your configured handbook key), choose **Guides**, and search for **HomesteadGlow**. The English/German guide contains the seven light types with clickable links to their actual crafting recipes, placement and editing instructions, string anchors and wrapping, customization, settings, survival costs, troubleshooting and performance notes. The native guide requires no extra runtime code.

## Technical settings and selectable mixed bulbs

The Technical tab is available in every decoration editor and in Mod Settings. All preferences are client-side and saved automatically. Set visibility (32–256 blocks), full-detail threshold, cable, radial shaft and native god-ray ranges, decoration/bulb/shaft budgets, and fade width independently. Automatic LOD substitutes a lower-poly bulb at distance; disable it for full detail. Smooth fade affects only decoration fragments and the mod’s glow contribution. **Auto (balanced)** applies a conservative profile based on the game’s current view distance (up to 128 blocks); **Reset defaults** restores factory technical values, not keybinds or other settings. Actual range is limited by the game's loaded chunks, view distance and the per-client nearby decoration limit and bounded 480 KB snapshot. Existing configured visibility is retained within the new supported range. **Maximum decorations** now ranges from 4–512; the old default 64 and Auto setting 48 are retained. The server honors the requested decoration limit up to 512, while keeping each snapshot below 480 KB. Very dense scenes may reach the independent bulb budget or packet cap before 512 decorations. Raising the rendering limit does not raise the world-wide saved-decoration cap or force chunks to load.

In Appearance, **Mixed bulb design** lets you individually enable or disable Classic cube, Round, Oval and Candle shapes. Every nonempty combination is supported; the last selected design cannot be deselected, and the selection is retained when the mix switch is off. **Size variation** is independently adjustable from 0–200% in increments of 10%; at 200% individual bulbs can range from 10% to 300% of the selected base size. Both use the saved seed and do not move bulbs or consume new materials. Existing single-shape and 0.4.0 mixed decorations retain their exact prior shapes and sizes unless edited.

## Placing decorations

Craft the appropriate light item, hold it in your active hotbar slot, aim at a compatible surface and right-click. A lightweight ghost preview appears when your aim settles on a compatible tile. The editor then discovers the complete connected decoration, and its own live preview reflects your changes. Press **Apply** to commit. Existing decorations of the held type can also be edited by right-clicking their rendered lights or attachment.

| Crafted light | Target |
| --- | --- |
| Tree Light | Living tree trunk, branches and foliage |
| Roof Light | Compatible roof surfaces |
| Frame Light | Windows and door openings, including compatible modded windows |
| Fence Light | Fences and gates |
| Ceiling Light | Exposed undersides of compatible construction blocks |
| Hanging Light | Wall, roof and block edges |
| String Light | Two or more exposed attachment faces |

The preliminary surface previews show a sample on the targeted tile, not a scan of the entire structure. Turquoise markers identify locally compatible anchors; red marks a recognized host with no usable sample; no preview appears on incompatible targets. The full placement is validated by the server, including claims, reach and material costs. No preview consumes materials or saves anything.

### Suspended strings

With String Lights held, right-click the first exposed attachment. The confirmed start marker is gold. Then either:
- Right-click the next support to finish a simple two-point string, as before.
- Shift + right-click each intermediate guide point (blue). Right-click normally on the final support. A multi-anchor route supports up to 16 total anchors, with each leg 0.5–32 blocks and up to 60 blocks of total routed section length. The route must stay inside the bounded relative coordinate range.
- Shift + Backspace (rebindable in Controls) undoes the last pending point. Ctrl + Shift + right-click cancels the entire pending string. Each accepted point refreshes the two-minute placement lease.

The cable and bulbs follow your aim; accepted sections stay in place. Amber indicates a pending local check, turquoise a clear candidate and red a blocked or invalid span. Multi-anchor routes start tight to follow corners and arches; ordinary two-point strings retain their original initial sag. When the straight path would cut through a nearby trunk or block corner, the string automatically follows the outside face planes. Choose the next side of the trunk (left or right) at the same or a higher level; no extra corner anchor is needed. Opposite faces of a single trunk column can route via either side, preferring the shorter clear route. Automatic bends are not counted as anchor points. The existing straight path is kept when clear. Real obstructions, unloaded chunks and denied claims still block placement; this is local corner routing rather than arbitrary obstacle pathfinding.

In the Placement tab, select an anchor and choose Move, Insert after or Remove (minimum two anchors). The selected anchor is highlighted if attachment markers are enabled. Move/Insert returns to world aim with a temporary route preview; right-click to select the new support and return to the editor. Ctrl + Shift + right-click or the undo shortcut cancels the point edit. The editor's Tight/Sagging buttons clear section overrides and set global sag. Select a section to change just its sag or reset it to global. Count is independent of route length. Use Sequence animation to follow the whole string continuously, including corners. Apply commits the entire route as one decoration; Cancel discards the draft, with no material charges until Apply.


## Editing and locating

**Default: Ctrl + Shift + L.** Aim at a bulb, hanging cord, string cable or occupied compatible attachment and use the HomesteadGlow edit/locate shortcut. A single target opens its editor directly. If several decorations share a host, choose which one to edit. If none is aimed at, the nearby decoration locator opens. It lists permitted decorations within reach, highlights each selection, and includes the Mod Settings button even if the list is empty.

Ctrl + Shift + right-click is an optional additional editing method, enabled by default. Ordinary right-click without a light item is not intercepted. The modifier chord only consumes input when an editable decoration is found or an active string placement is cancelled.

## Global client settings

Open **Mod settings** from any decoration editor or the locator. These preferences are per client, not per decoration:

- Edit/locate shortcut: press Change and a key, optionally with Ctrl and Shift. Esc cancels capture. Exact registered binding conflicts are rejected; Alt is not offered because it releases the cursor. The shortcut can also be changed under Vintage Story Settings → Controls. Both use the same native key mapping; no separate shortcut file.
- Alternative mouse editing: on/off.
- Preliminary placement previews: on/off.
- Attachment markers: on/off.
- Ghost opacity: 20–100% (default 60%); markers remain distinct.
- Preview detail: Low (up to 4), Balanced (up to 8, default), Detailed (up to 16) sample bulbs per selected surface tile. Hanging strands have an additional cap of 2/3/5. Suspended strings retain their full bounded multi-anchor preview.

## Decoration editor

Five tabs share one live preview and editing session:

- **Placement:** bulb count, type-specific arrangements, tree sections, frame sides, hanging length and spacing, string route, individual anchors and section sag.
- **Appearance:** nine combinable colours, bulb size, shape and orientation, mixed shapes, individual size variation, 2D/3D cables, colour, thickness, visibility and sag.
- **Effects:** 15 animations, speed, brightness, axis, reverse direction, trails, day/night schedule, adjustable local radial shafts and native game god-ray contribution.
- **Presets & groups:** six local presets, copy/paste appearance, synchronization modes and permitted nearby group light-effect changes.
- **Technical:** per-client visibility, level of detail, cable and ray ranges, rendering budgets, fading, Auto and Reset.

Global Mod Settings is available from the footer. The regular editor preview is not disabled by the preliminary preview setting. Apply commits the draft; Cancel discards it. Remove deletes an existing decoration and returns previously paid lights when applicable.

## Survival and multiplayer

Each grid recipe yields 16 matching lights. One craft item pays for each added bulb in survival; removing or reducing returns only previously paid bulbs. Creative placements do not create free refunds. The server is authoritative for layout, permission, reach, materials, editing sessions and saved records. Decorative bulbs are not actual block-light emitters.

## Performance

- No terrain light updates, block replacements, chunk loading, physics or per-bulb network traffic.
- Preliminary aim is sampled every 80 ms. Surface previews wait for a brief stable aim, sample one compatible tile only, cache the result, and reuse a single temporary mesh. Strings use the bounded multi-anchor ghost and settled clearance check. Automatic corner routing tests only a small number of local candidates when aim settles or an anchor is confirmed, then caches the resolved bends; no per-frame world traversal.
- Ghosts are translucent, depth-tested and leave the native game glow mask untouched.
- Full discovery only happens after explicit placement/edit requests and uses cooperative bounded server work.
- Placed-light geometry is cached, with bounded visibility/validation work and separate optional ray budgets.

## Compatibility and upgrading from Boughglimmer

HomesteadGlow 0.3.15 replaces the former Boughglimmer mod with the new mod ID `homesteadglow`. All seven item codes, assets, assembly, namespace, network channel, UI identifiers and configuration names use the new ID. The old name remains only in migration mappings and related documentation/tests.

To upgrade an existing world:

1. Stop the game/server and back up the world and client settings.
2. Remove the former mod ZIP from the server and every client. Install HomesteadGlow 0.4.2 only; the two mods must not be used together.
3. Allow Vintage Story's native automatic remapping (enabled by default; server setting `DisableAutoRemap: false`). The bundled one-time item remaps preserve all seven existing numeric item IDs so existing inventories and containers can resolve their items under the new codes.
4. Start the server, check existing decorations and saved items, and save the world normally.

The decoration registry is migrated automatically to the new save key, preserving layouts, anchors, colours, effects, payment balances, and groups. The old save key remains as a backup and is never read again once the new key exists. Existing client configuration, presets and native key bindings are carried over if their corresponding new settings do not already exist. Fresh installations need no former mod.

Save format 15 is unchanged from 0.4.1. Network protocol v19 adds the client-selected nearby decoration budget while retaining the shape palette and expanded variation. Format-14 records retain their existing mixed designs and sizes, with all four shapes selected. Older records migrate with mixing disabled and no size variation. The item IDs, registry key and crafting recipes remain unchanged; server and client must use the same release. Do not downgrade after migration; restore a backup instead. No game files or external mod DLLs are bundled.
