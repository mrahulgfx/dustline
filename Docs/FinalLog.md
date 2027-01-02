# Final log, 1 January 2027

Development of Dustline ended on this day. The game is a pre-release with its source open. This is what the last day brought, in the order of the commits.

## The last day

- Missions 2 to 5: Salt Flats, Quarry, Pump Station Nine and Northgate, each with a briefing, films, radio, cameras, computers and a way home. Rain, lying snow, falling snow and night.
- Jumping, a live map from above, security cameras.
- Faults found by comparing with Outpost 07: empty last stands, hits from 45 meters, boulders like air, routes through walls, loud rain, white soldiers on snow.
- Missions load in 3 to 4 seconds instead of 11. A mission that is looked at in the list loads ahead.
- `Dustline.exe`, built by `Tools/build.ps1`.
- Supply crates. The player starts with two guns and finds the others. Crates also hold rounds, grenades and bandages, and are marked green on the radar and the map.
- Hand grenades (G) and flashbangs (F). Guards throw grenades at whoever stays put for 11 seconds, but not on Easy.
- Harder fights: wounds heal only to the next quarter, guards on Normal hit 60 percent harder than on Easy, and there is a fourth level, Endless.
- Wave Mode: endless waves that grow stronger, crates refilled with every wave, the best wave is kept.
- A training ground with eight short tasks.
- An ending after the fifth mission.

## One day later, 2 January 2027

- Houses and cabins of missions 2 to 5 can be entered: a door that swings open, floor, light, shelves, bunks. They were solid blocks. `Tools/places.py` builds them, and the new army truck, with Blender.
- The real guns lie in the supply crates, one in each, most of them inside houses. The second crate also holds a silencer for the LANNER, which guards hear only from 9 meters.
- Painted steel and canvas have surfaces of their own (`Tools/surfaces.py`). Before, most of what stands in missions 2 to 5 was plain colour.
- Lamps, flashes and fire glow beyond their edges (`GlowPass`), and sunlit dust shows the shadows of houses in the air.
- Nobody walks through what is drawn any more: 2,363 such places were found by going over every half meter of all maps, and 9 are left. `Tools/solids.py`, and a test that keeps it so.
- GTX 1650, 1080p: Outpost 07 135 FPS, Northgate 85 FPS, before 173 and 110.
- T puts the silencer on and takes it off. The settings fit their panels, the restart icon is a real one, and the menus have a yellow pointer (`Game/Platform/Pointer.cs`).
- A loading screen with a real bar (`Game/Platform/Splash.cs`), settings in five pages, music, effects and voices with a slider each, and flat buttons that fill with amber instead of getting a line.

## How it was checked

All parts of `Dustline.Tests` passed, and the finished exe started every mission outside the screen. A bot wins each mission. Grenades, crates, training and endless waves have tests of their own (part `supplies`).
Nobody has played the changes from supply crates on by hand.

## What would come next

- Play everything by hand and tune it: how many crates, how hard the guards hit, how fast the endless waves grow.
- A person's hand for the throw. Now the gun dips and comes up again.
- Better models for Hale, Tanya, David and Reed.
- Guards that run from grenades, and more kinds of guards.
- Saving at goals within a mission.

## Before the art may be given away

The repository holds no models, pictures or sounds. A download with them needs three answers first: where the first-person arms come from, whether the soldiers' shouts may be passed on,
and that the credits can be read in the game. Nothing of Mixamo's raw files or the raw voice clips may be shared.
