# HUD and menus: design and plan

Approved by the owner on 31 December 2026. Order of work: HUD and menus, wave mode, more basics (pistol and switching, binoculars, map, medkits), missions.

## What it is

A sparse military HUD laid out like the game IGI, in the Rust game's font (Rajdhani) and gold. No art of another game is used.

- **HUD:** health at the bottom left, gun and ammunition at the bottom right, a round radar at the top left. The top right stays free for the waves. The radar shows walls and only the guards the player has seen. Crosshair and wound marks stay as they are.
- **Start menu:** Outpost 07, Quit. Wave Mode joins it when it works.
- **Esc pauses:** Resume, Restart, Main Menu, Quit. Losing the focus pauses too, except in the live version.
- **Death:** a line of text over the existing fall, then the existing restart.
- **Words approved:** the menu entries above, `HP`, `RELOAD`, `NO AMMO`, `PAUSED`, `YOU ARE DOWN`. Any other word needs the owner's yes.

## How it is built

- `OverlayQuad` (Engine) is one 64-byte flat shape or letter in pixels. `RenderFrameState.Overlay` carries them, `OverlayRenderer` (DirectX 12) draws them last with its own small pipeline, so scene code stays as it was.
- `FontAtlas` (Game/UI) bakes the letters with Windows' own GDI+ at the size of the screen. No package is needed.
- `Canvas` lays things out for a picture 864 units high, as the Rust HUD does. `Hud`, `Radar` and `GameMenu` draw on it, `GameUi` joins them.
- `Sightings` (Game/World) remembers which guards the player has seen, with the Rust game's rule.
- The software preview has no overlay and keeps its old behaviour: it starts at once and Esc closes it.

## Rejected

- Text through the effect sprites: they live in world space and have no texture.
- Windows Forms controls over the picture: they flicker over a DirectX swap chain.

## Checks

Menu flow, layout inside the picture at 4:3, 16:9 and 21:9, sightings, no allocations per frame, and drawn pixels on the graphics card.

## State

Built and verified on 31 December 2026: 96 tests, both startup checks. GTX 1650, 1080p: the overlay adds less than 0.1 ms to a frame and allocates nothing.

Left for joining the branches:

- `Assets/Fonts/*.ttf` is not in git. Copy it from `GameInRust/native/assets/fonts` and list it in `Tools/AssetPipeline`.
- With the multisampled scene target, `OverlayRenderer` has to use its sample count, or draw after the resolve.
