# Outpost 07: the short raid

1 January 2027. **Approved by the owner on 1 January 2027 and built the same day.** The owner chose the six-step raid over all ten steps of the old game.

## Why

Outpost 07 cannot be won: no goal, no ending, and the recorded radio lines are never heard. This is number 3 in `Docs/GameplayAudit.md`, the largest problem left. It is good when a first-time player knows at any moment what to do next, wants to finish, and gets an ending.

## The raid

| # | Step | Where (x, z) | Done when |
|---|---|---|---|
| 1 | Get in | inside the south gate (0, 15) | within 5.5 m |
| 2 | Take the manifest | table in the western house (-17.6, 2.2), a guard inside | E within 2.8 m |
| 3 | Photograph the crates | (6, -10) | E while looking at them, up to 45 m, nothing in between |
| 4 | Blow up the fuel truck | the yard before the garage door (9, 21) | charge planted with E within 4.8 m, 7 s fuse |
| 5 | Hold out | helicopter (13, -5) | 50 s within 17 m of it. The clock stops while the player is farther away |
| 6 | Climb aboard | helicopter | E within 6.5 m |

- After step 3 Kestrel, Tanya and David speak their three recorded lines.
- With step 5 everybody left comes. After 6 s more attack, and once again 24 s later, up to nine at once, out of sight as in the waves. The rotor starts turning.
- Falling ends the raid: MISSION FAILED, start again. No checkpoint, since it is short.
- About 105 m of ways. With the fights I expect 4 to 6 minutes. Only a playtest can tell.

## Different from the old game

- **The truck** stood 4 m from the helicopter the player escapes in. In the yard before the garage it is 26 m away. The player passes it on the way in, comes back for it, and then crosses the outpost once more. (First planned at (13, 10), which a test showed to be inside the closed garage.)
- **Left out:** observation point, cameras, alarm power (all outside this map), and Tanya's first line, "Four patrols, two cameras", which would be untrue.
- **Kestrel at the gate** is not there during the raid, because the player is Kestrel. They stay for everything else.
- **"Before sunrise" and "05:40"** do not fit the daylight of this level, so both are left out of the briefing.
- **Added while building, as the owner asked for cutscenes and drums that explode:** a flight over the outpost at the start and the helicopter leaving at the end (any key skips), and red drums that burst at the second hit and set off their neighbours.
- No rating with stars, no arm that reaches out for the manifest.

## Every word on the screen

New here, all from the old game unless marked **changed**.

Briefing, new page before the raid with DEPLOY and BACK:
- OPERATION SILENT HORIZON
- Satellite imagery has identified coalition equipment inside an abandoned border checkpoint occupied by the Saltmen.
- Kestrel is deployed outside the perimeter. (**changed**: without "before sunrise")
- LOCATION: Southern Karsovia. ENVIRONMENT: Desert military checkpoint. DIFFICULTY: as chosen

Goals:
1. INFILTRATE OUTPOST 07
2. RECOVER THE AIRCRAFT'S CARGO MANIFEST
3. PHOTOGRAPH THE UNIDENTIFIED MILITARY EQUIPMENT
4. DESTROY THE FUEL TRUCK
5. REACH THE EXTRACTION POINT
6. BOARD THE HELICOPTER

Notes under the crosshair:
- PRESS E TO TAKE THE MANIFEST
- PRESS E TO TAKE THE PHOTOGRAPH
- PRESS E TO PLANT THE CHARGE
- CHARGE SET. GET CLEAR
- PRESS E TO CLIMB ABOARD

Small: OBJECTIVE COMPLETE, the step as 02 / 06, the distance as 34 M, the seconds as 50 S.

Radio, name and words while they are spoken:
- ADRIAN COLE / KESTREL: These containers are ours.
- TANYA VOLKOV / ECHO: That's impossible. According to the records, they were destroyed six months ago.
- DAVID MERCER / SPECTER: Well, somebody forgot to tell the containers.

Ending, on the result page (MISSION COMPLETE, TIME, KILLS and ACCURACY are there already), with OBJECTIVES as 6 / 6:
- The manifest reveals that the missing aircraft was transporting a classified device designated HORIZON-01.
- Several containers bear Directorate Seven identification numbers.
- An intercepted radio transmission identifies a second facility in the salt flats.

## How it looks

Calm, as the owner asked for the HUD. The goal takes the place where wave mode counts its waves:

```
(radar)                                                 02 / 06
                                 RECOVER THE AIRCRAFT'S CARGO MANIFEST


                              ◆ 34 M      <- floats over the place, gone when there

                           PRESS E TO TAKE THE MANIFEST
(body, health)                                       (gun, rounds)
```

OBJECTIVE COMPLETE shows large for 2.2 s, as WAVE CLEARED does today. A gold diamond on the radar shows the way.

## Approaches

1. **A small raid class beside `WaveMode`, its steps in a JSON file of the level (picked).** `WaveMode` already shows how such a mode joins session, screen and result. Places and times can be changed with the live version running.
2. Everything as code in `OutpostSession`. Less to write, but the session is long already and places could not be tuned without a build.
3. The old game's whole mission system for twelve missions. Right once there are more maps, far too much for one.

## What changes

- `Game/World/RaidMode.cs`, `RaidScene.cs` (films), `SetPieces.cs` (truck, charge, manifest, rotor, drums) and `Assets/Maps/Outpost07/raid.json`: steps, clock, reinforcements, who is present.
- E key: `MovementInputState`, input collector. Screen: `Hud`, `Radar`, briefing and result in `GameMenu`.
- Models: `truck.glb` is there. `charge.glb` and the sounds `boom`, `beep`, `rotor` and `camera_off` are copied from the old game's folder, where they are approved and credited. Nothing is downloaded.
- The truck is an obstacle for player, guards and bullets, and stays one as a burnt wreck.
- Not touched: guard numbers, soldiers' speeds, guns, approved sounds, wave mode.

## Checks

- Tests first: every step in its order and only there, the clock that stops, reinforcements, failing, starting again, the way from step to step, no allocations.
- A bot plays the whole raid to its end.
- All tests, both startup checks, frame time with nine attackers, pictures of every step.
- The owner plays it. Whether the guards are a threat (number 4 of the audit) is decided after that, not before.
