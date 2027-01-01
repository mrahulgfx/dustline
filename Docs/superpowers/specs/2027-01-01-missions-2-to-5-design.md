# Missions 2 to 5, IGI basics and weather

Asked for by the owner on 1 January 2027, before going to sleep: "Make the missions 2 to 5 like the way u have made in mission 1",
proper films and radio talk, bigger maps with scattered goals, one mission in rain, one with snow lying, one with snow falling, small
things as in IGI (security cameras, a map, computers that switch cameras off), jumping, and all of it smooth. "Learn from IGI how it
handles the game... Don't make it too much copied... it should be complete... Don't stop unless everything is over and tested."

## What comes from where

- Maps, guards, goals, their words and the endings are the owner's own, from `GameInRust` (`places.rs`, `story.rs`, `assets/level`).
- From IGI only behaviour, seen by playing: a live map from above on a field computer, cameras that sweep and call the guards, a computer that
  switches them off, speech below the picture in films. No code, model, sound or text.
- New spoken lines are ours, with the approved voices. **They were written while the owner slept and need their yes.**

| | Mission | Weather and light | Goals |
|---|---|---|---|
| 1 | Outpost 07 | clear morning | plus: switch the cameras off at a computer |
| 2 | Salt Flats Relay | white noon | cross the flats, archive, backup power, supply truck, hold, fly out |
| 3 | The Quarry | rain | alarm, free Reed, flight recorder, hold on the upper terrace, fly out with Reed |
| 4 | Pump Station Nine | clear night, snow on the ground | cameras, transfer line, records, schedule, two charges, hold, fly out |
| 5 | Northgate | dawn, snow falling | border gate, commander, two trucks, case, hold, fly out |

## How it is built

- A mission is a folder in `Assets/Maps` with `raid.json` (`RaidPlan`), `characters.json`, `environment.json` and the old level's `.glb` and `.txt`.
  Outpost 07 keeps its files. `Missions` lists them.
- `Lands` has the shape of the ground of each place, ported from `places.rs`. The mesh made from it is what people walk on, as before.
- One mission is loaded at a time. Choosing another loads its models in the background while the briefing page is up.
- Weather is a few numbers in `environment.json` (rain, snow, falling snow, clouds, night) that the shader and `Weather` read.

## Left out

Driving, gunships, ladders, zip lines, searching bodies, grenades. The old game had them; each would need its own system here.

## State of the work

Built and tested in the night of 1 January 2027; the owner has not played it yet. All 16 test parts pass, each mission has a bot that wins it, and
the real window changes between missions. `D:\Dustline-Pictures\Headquarters\missions.py` wrote the three JSON files of missions 2 to 5: change
them there, or edit the files and stop using it.

## Spoken lines

The owner approved all 33 on 1 January 2027. They are in the game with voices made by `Tools/voices.py`. A changed line needs a new recording: change it in `raid.json` and run the tool.

**SaltFlats**

- `brief2_0` Colonel Hale: The manifest points to a relay station in the salt desert. That is how they talk to each other.
- `brief2_1` Tanya Volkov: There is no cover out there. Stay low and use the rocks.
- `brief2_2` Colonel Hale: Copy their archive, cut the power, and stop the supply truck.
- `brief2_3` Adrian Cole: And if they see me coming?
- `brief2_4` David Mercer: Then at least they'll have something to report.
- `radio2_0` Tanya Volkov: The relay is east of you, under the tall mast. Cross the flats.
- `radio2_1` Tanya Volkov: The archive computer is ahead of you. Watch the cameras.
- `radio2_2` Colonel Hale: They called for help. Get to the helicopter.

**Quarry**

- `brief3_0` Tanya Volkov: The voice on the tape is Noah Reed. He flew the missing aircraft.
- `brief3_1` Colonel Hale: They are holding him in a quarry. The rain will keep their heads down.
- `brief3_2` Colonel Hale: Switch off the alarm before you open his cell.
- `brief3_3` David Mercer: I'll pick you both up on the upper terrace.
- `brief3_4` Adrian Cole: Keep the engine running.
- `radio3_0` Tanya Volkov: Take the haul road down. The cells are at the bottom of the pit.
- `radio3_3` David Mercer: Strap in. This will be rough.
- `radio3_1` Noah Reed: I can walk. Get me out of here.
- `radio3_2` Tanya Volkov: That's the recorder. Now bring him up the south ramp.

**PumpStation**

- `brief4_0` Tanya Volkov: Doctor Markovic was taken to the coast. Pump Station Nine.
- `brief4_1` Colonel Hale: Somebody there gives the Saltmen their orders. Find out who.
- `brief4_2` Tanya Volkov: The records are in the administration building. The cameras come first.
- `brief4_3` David Mercer: And since you're there, two fuel tanks would look better without fuel.
- `brief4_4` Adrian Cole: You're starting to sound like me.
- `radio4_0` Tanya Volkov: Cold and quiet. Let's keep it that way.
- `radio4_1` Tanya Volkov: That's the schedule. Now the tanks.
- `radio4_2` Colonel Hale: The whole coast saw that. Get to the docks.

**Northgate**

- `brief5_0` Colonel Hale: Black Meridian takes the equipment over the northern border this morning.
- `brief5_1` Tanya Volkov: One road, one gate, and snow on both sides.
- `brief5_2` Colonel Hale: Close the gate, stop the convoy, and bring me the case.
- `brief5_3` David Mercer: Dress warm. It's fourteen below.
- `brief5_4` Adrian Cole: I'll keep moving.
- `radio5_0` Tanya Volkov: The crossing is north of you. Follow the road through the pass.
- `radio5_1` Tanya Volkov: The gate is down. They're not going anywhere.
- `radio5_2` Colonel Hale: Take the case and get out. They know where you are.

New words on the screen, which still wait for the owner's yes: MISSIONS, NEXT MISSION, LOADING, SPACE JUMP, E USE, M MAP, and the names, goals and endings of missions 2 to 5, which come
from the old game.
