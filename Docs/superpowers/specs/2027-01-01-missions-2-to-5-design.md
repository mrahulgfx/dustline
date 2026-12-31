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

- A mission is a folder in `Assets/Maps` with `mission.json` (`RaidPlan`), `characters.json`, `environment.json` and the old level's `.glb` and `.txt`.
  Outpost 07 keeps its files. `Missions` lists them.
- `Lands` has the shape of the ground of each place, ported from `places.rs`. The mesh made from it is what people walk on, as before.
- One mission is loaded at a time. Choosing another loads its models in the background while the briefing page is up.
- Weather is a few numbers in `environment.json` (rain, snow, falling snow, clouds, night) that the shader and `Weather` read.

## Left out

Driving, gunships, ladders, zip lines, searching bodies, grenades. The old game had them; each would need its own system here.

## State of the work (updated as it goes)

- Done and committed: tune only in menus; jump; cameras, computer, live map (M); `RaidPlan.Missions`; `LoadedMission`; `Lands`; weather in the shader and
  `Weather`; missions 2 to 5 with voices; the missions page; `MissionTests` (parts `mission2` to `mission5`, each with a bot).
- `D:\Dustline-Pictures\Headquarters\missions.py` writes the three JSON files of missions 2 to 5. Keep changes there, or edit the files and stop using it.
- Pictures of a mission: `MISSION=Northgate bash D:/Dustline-Pictures/Headquarters/film.sh tour m5`. Tests side by side: `t.sh mission2 mission3 ...` in the same folder.
- Still to do: bullets through needles; look at every mission again; test the missions page and loading in the background in the real window; speed and
  memory of every mission; the way home films; full test run; CREDITS and docs; `CLAUDE.md`; summary for the owner with the list of new lines.
