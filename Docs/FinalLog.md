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

## How it was checked

All parts of `Dustline.Tests` passed, and the finished exe started every mission outside the screen. A bot wins each mission. Grenades, crates, training and endless waves have tests of their own (part `supplies`).
Nobody has played the changes from supply crates on by hand.

## What would come next

- Play everything by hand and tune it: how many crates, how hard the guards hit, how fast the endless waves grow.
- A person's hand for the throw. Now the gun dips and comes up again.
- Better models for the places of missions 2 to 5, and for Hale, Tanya, David and Reed.
- Guards that run from grenades, and more kinds of guards.
- Saving at goals within a mission.

## Before the art may be given away

The repository holds no models, pictures or sounds. A download with them needs three answers first: where the first-person arms come from, whether the soldiers' shouts may be passed on,
and that the credits can be read in the game. Nothing of Mixamo's raw files or the raw voice clips may be shared.
