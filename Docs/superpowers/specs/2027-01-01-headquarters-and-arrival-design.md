# Headquarters briefing, arrival by truck, menu effects and game music

Asked for by the owner on 1 January 2027: "make proper cutscenes, where show the headquarters from where we get the mission
briefing", "let the character come and land from a truck", "menu button effects like IGI game", "a different in-game bgm using
google flow". The owner approved the eleven spoken lines after hearing them.

## The way in

1. **Headquarters**, 29 seconds, seven pictures with one line each. Kestrel walks in; Hale, Tanya and David stand round a lit map.
2. **The place**: the three pictures the owner approved before, unchanged.
3. **The truck** rolls up to the barrier. Kestrel comes out of its open back, jumps down and walks on.
4. The drop into the player's own eyes, now with Kestrel standing where it ends.

A key goes from the headquarters to the place, and from there into the game. Starting over skips all of it, as before.

## How it is built

- The room is a model of our own, `Tools/headquarters.py`, 14 m under the outpost. Nothing had to change for a second place: its
  lamps are one more room in `environment.json`, with white light. Its big screen shows a picture of the outpost taken in the game.
- `RaidCast` has whoever only appears in films. It poses them with the game's own `SoldierRig`, which learned to move the jaw and to
  raise a hand. `RaidScene` is the timetable and the cameras. Words, places and cameras are data in `raid.json`.
- `TruckFigure` draws both trucks from the same parts. Its wheels turn as far as it rolls.
- Mouths follow the loudness of the recordings, 25 times a second (`Tools/voices.py --mouths`).
- Lights of the menu run in from the left within 0.13 s, plates give under the button, and four clicks of our own answer. With
  animations switched off in Windows the light is simply there.

## Rejected

- A second level file with loading in between: seconds of black for half a minute of film.
- Recorded video: hundreds of megabytes, and it would not match the player's settings.

## Not done

Blinking, seated staff, and shadows from the lamps in the room (the dark under people and furniture is stored in the model).
