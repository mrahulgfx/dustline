# Outpost 07 raid: implementation plan

**Goal:** make Outpost 07 a raid that can be won. **Spec:** `../specs/2027-01-01-outpost-07-raid-design.md`, whose words, places and seconds bind every task. Built in one session, tests first, one commit per task.

**Architecture:** `RaidPlan` (data, `raid.json`) says what and where. `RaidMode` (rules) runs it beside `WaveMode` inside `OutpostSession`. `RaidPieces` holds what can be seen of it. `Hud`, `Radar` and `GameMenu` only read `RaidMode`.

**Constraints:** no new word beyond the spec. Guard numbers, soldiers' speeds, guns and approved sounds stay. Nothing is downloaded. 0 bytes per frame and step. One user of the graphics card at a time.

## Tasks

1. **Rules.** `Game/World/RaidPlan.cs`, `Game/World/RaidMode.cs`, `Assets/Maps/Outpost07/raid.json`. `OutpostSession.StartRaid(Difficulty)`, `Raid`, `RaidPlan`. `MovementInputState.UsePressed` (E). `GuardSquad.Hear(Vector3, float)`, `Guard.Pursue`. Test part `raid`: words and ways, order of steps, photograph needs the view, one charge, blast near and far, clock, reinforcements, winning, failing, starting again, radio.
2. **Pieces.** `Game/World/RaidPieces.cs`: truck, wreck, charge, ledger, rotor. Table and truck block people and bullets. `CombatEffects.Blast` and `Smolder`. Sounds and `charge.glb` listed in the importer.
3. **Screen.** Goal line, marker, prompt, radio captions, radar diamond, briefing page, result. Extends the tests that everything fits, that menus lead somewhere, and that drawing allocates nothing.
4. **Whole raid.** A bot plays from the briefing to MISSION COMPLETE. Pictures of each step, frame time with nine attackers, all tests, both startup checks, notes.

## Review focus

- E pressed far away, twice, or while dead: nothing happens, never a second charge.
- Leaving the helicopter during the 50 seconds: the clock waits and goes on.
- Falling with the fuse burning, then starting again: whole truck, no charge, first step.
- Wave mode right after a raid: truck whole, no goal line, Kestrel gone as before, waves unchanged.
- Everybody shot before step 5: reinforcements still come.
