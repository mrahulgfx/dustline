# Gameplay audit, Outpost 07

31 December 2026. Audited: branch `claude/hud` at `848e2b7`, the newest playable game (sound, menus, waves, eight guns). `main` has none of these, and its uncommitted lighting work was not measured. No game code was changed.

Machine: GTX 1650 4 GB, Ryzen 5 5600H, 60.019 Hz screen, Windows pointer acceleration on. Measured in an instrumented copy. Evidence: `D:\Dustline-Pictures\Gameplay-Audit` (`captures`, `logs`, `harness`).

## Verdict

The game is fast enough. It feels bad because of input delay, movement without weight, weak shots and a level without a goal. None of that needs a rewrite. The menus are not the problem.

## Problems, most important first

| # | Problem | Evidence | Smallest fix |
|---|---|---|---|
| 1 | **Input reaches the screen late** | 49 ms from reading input to the picture, in a window and at 1080p fullscreen. Two or more finished frames always wait in the swap chain. | Frame-latency wait with a queue of one. Tried in the copy: **33 ms**, steadier frames, none dropped. |
| 2 | **Mouse aim is not 1:1** | `GameWindow.FollowMouse` turns the view by pointer pixels, which Windows accelerates. The Rust game read raw movement; its 0.0021 was kept. | Read raw input (`WM_INPUT`) while the mouse is captured. |
| 3 | **The level has no purpose** | `OUTPOST 07` cannot be won: `Outcome` only becomes true in waves. The one figure under its name is a kill count. 49 recorded radio lines are loaded and nothing calls `Speak`. | Port the approved mission from `story.rs`, cut to this map. |
| 4 | **Guards are hardly a threat** | Standing still in the open before three guards on Normal, the player lives 10.6 to 13.3 s. Three body shots kill a guard in 0.21 s. | Tune accuracy over time in view. Needs a playtest and the owner's OK, since the numbers are approved. |
| 5 | **Movement has no weight** | Full 4.0 m/s in the first step, to 0 in one step, 5.6 to 4.0 in one step when Shift is let go. | Ease the speed over about 0.1 s. Top speeds stay. |
| 6 | **Uneven motion** | Nothing is drawn between steps. At 1080p fullscreen 73 of 450 frames (16 %) showed a repeated or doubled step in a bad stretch, and almost none in others. The screen drifts past the 60 Hz step about every 53 s. | Draw between the last two steps; apply mouse turning every frame, not interpolated. |
| 7 | **The own rifle is drowned out** | Loudest 50 ms as played: a guard's rifle is 0.7 dB louder than the player's at 5 m and only 4 dB quieter at 20 m. A hit on a body is 0.7 dB louder than the shot. Guards use the same two takes at every distance. | Rebalance gains, no new files. A sound from the side is silent in the far ear: keep some of it. Codex's files. |
| 8 | **Aimed shots show almost nothing** | The flash lasts 45 ms and hides behind the rear sight. It throws no light. The ejected case crosses the view large. | A short light from the shot, and the case thrown further aside. |
| 9 | **1.2 GB of memory wasted** | 2.6 GB private. 1,220 MB of the 1,370 MB live heap are texture levels kept after upload. | Let go of them after upload. |
| 10 | **Things float, some guards vanish** | No darkening where cars meet the ground. Two of seven guards differ from what is behind them by only 15 to 22 of 255 at 10 to 18 m; the others by 38 to 68. | Contact shade under vehicles; move those two posts or light them. Decide after the lighting work is merged. |

## Checked and not to blame

- **Frame rate:** VSync on, 60 FPS median, 54 to 58 FPS 1% low, 4.6 ms GPU at 1080p. In a 25 s wave fight (1152x648, VSync off) no frame took over 11 ms.
- **Simulation:** 0.11 ms median, 0.89 ms at the 99th percentile over a whole five-wave fight. One step took 11.7 ms, when the first wave starts.
- **Allocations:** none in a normal frame. One collection in 25 s of fighting.
- **Bobbing:** the eye moves 30 mm, the muzzle 20 x 45 pixels, walking or sprinting. That is modest. The jerk is more likely 5 and 6, so change those before the bob.
- **Recoil:** ten aimed shots climb 4.1 degrees and 1.2 remain. Shot, flash and sound start in the same step. Judge again after 1, 2, 7 and 8.
- **Tests:** 120 of 120 pass, startup check passes.

## Limits

- The three guard figures in 4 come from a fixed random seed: an indication, not an average.
- Pointer acceleration, measured afterwards: the same way of the hand turned the view by 10.8 degrees when slow and 39 when fast.
- Not measured: a fight at 1080p fullscreen, 1000 Hz mouse load, key-to-screen time with a camera, how the sound feels to a listener.
- `FrameMetricsTracker` keeps 240 frames, so a "1% low" read from it covers one to four seconds. Older figures in the notes may rest on that.
- Nobody has judged feel by hand in this audit. Measurements cannot replace the owner's playtest.

## Done

- **1 and 2**, on `claude/response`: 49.2 to 16.5 ms from input to screen, and the mouse is read directly. The owner found it better. Figures: `Docs/Rendering.md`.
- **5 and 6**, same branch: speed builds up and fades within 0.1 s, and frames are drawn between steps: 7 repeated and 7 doubled frames in a bad stretch became none. Waits for the owner's playtest.
- **The run**, asked for after that playtest: 6.2 m/s, a stride that pulses, a calm view and a gun that swings with the hand. Figures: `Docs/DevelopmentRoadmap.md`. The owner approved it.
- **The shot**: recoil that stays, a bigger flash, an echo outside, and a shove when hit. The owner approved it.
- **The guards**: two seconds of reeling after a hit, and two of them moved to where they can be seen. The owner approved it.
- **Screen and light**: a calm HUD after Project IGI (a body that empties and kneels, the held gun, the carried ones after a change) and hazier light. The owner approved it.
- **Guns and how they are held**: five guns with names of our own, the pistol's kick as in Project IGI, rifles carried and aimed from the shoulder. The owner approved it, and the new gun sounds too: `Docs/Audio.md`.
- **9, memory**: decoded textures are let go of after their upload. The running game at the title went from 2,761 to 879 MB. While loading it still needs about 3.1 GB for a moment. The people's models now load side by side, and the window came after 16 seconds instead of 19 to 26 on the same PC.

- **3, the mission**: OUTPOST 07 is a raid of six steps with a briefing, films, radio lines and an ending. A bot with a steady hand needs 78 seconds. The owner played it and approved it: `Docs/superpowers/specs/2027-01-01-outpost-07-raid-design.md`.

Open: 4, whether the guards are a threat. Decide it after the playtest.

## Order of work

Each step is its own commit on a branch from `claude/hud`, with before and after figures and a playtest.

1. **Response:** 1 and 2. `SwapChainPresenter`, `DirectX12SceneRenderer`, `GameWindow`, `WinFormsInputCollector`.
2. **Motion:** 5 and 6. `PlayerController`, `OutpostSession`, `GameWindow`.
3. **Memory:** 9. `TexturedScene` and the texture types.
4. **Shots:** 8, then 7 with Codex.
5. **Mission:** 3 and 4.

## The mission

`story.rs` already holds an approved OUTPOST 07: briefing, ten objectives, ending, and radio lines that are recorded. Its map reaches z = 103; ours ends at the roadblock, z = 41. These places fit ours: the communications building with the manifest (-17.6, 2.2), the containers to photograph (6, -10), the fuel truck (4, -5) and the helicopter (13, -5). The observation point, the camera switch (z = 66) and the alarm power (x = 44) lie outside and need new places or have to go. The first radio line speaks of four patrols and two cameras; this level has three patrols and no cameras.

In the story Kestrel is the player. Here he also stands at the gate as somebody else.

## Questions for the owner

1. May the approved sound levels and guard accuracy change?
2. Who stands at the gate, if the player is Kestrel?
3. Is `claude/hud` the base for this work? The lighting work in `main` has to be joined with it at some point.
