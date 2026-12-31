# The player's guns

All eight guns of the Rust game, ported from `game.rs`, `arms.rs` and `assets/grips.txt` in `GameInRust/native`, numbers and calibrated fingers included.

- `Assets/Data/Weapons/rack.json` lists them in the order of the keys 1 to 8 and says which the player carries into a mission (M4A1, P226, MP5SD). The waves hand out the whole rack. One file per gun holds everything that makes it different.
- `feed` decides how a gun is loaded: `magazine`, `pistol` (held up, magazine in the grip), `shells` (one by one, a shot interrupts it) or `belt`. `ReloadMotion` holds the timing of all four, `WeaponPose` where the gun is, `FirstPersonArm` the arms, with shoulders of their own for pistols.
- `PlayerCombat` owns the rack. Each gun is a `PlayerWeapon` with its own rounds and a `FirstPersonWeapon` with its own model. Changing takes about 0.35 s, and nothing fires on the way.
- The M1014 fires eight pellets that weaken between 9 and 32 meters. Several in one body count as one hit.
- The M110's telescope covers the picture, hides the gun and slows the mouse to a fifth.
- A mission starts with 120 rounds for the M4A1, as in the Rust game. It was 60 before.
- Embedded pictures are named after their content, so the arms of all guns share their textures.

## Checks

The test part `guns` puts every gun through its sights, both reloads, its sounds and its parts. GTX 1650, 1080p: 466 MiB with all guns against 362 with one, the same frame rate, less than a second more to load. Pictures: `D:/Dustline-Pictures/Phase7-Guns`.

## Not there

- Attachments. In the Rust game most guns start with a suppressor, sight, grip or light. Here they are as they were made.
- Single fire, holding the breath, extended magazines, picking guns up. Guards all carry the M4A1.
- The editor still opens the M4A1 only. `Studio` takes the name of any gun file.
- `CREDITS.txt` names no source for the P226 model or for the first-person arms. Both need one before any release.
- Aiming the M1014, the open end of the stock shows at the lower edge, because the stock reaches past the eye.
