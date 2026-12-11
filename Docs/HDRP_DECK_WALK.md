# Deck walking and E-to-interact (bigger boats)

Walk the deck of the bigger boats in first person and work the boat from its own stations.

Walkable classes: IMOCA, J-Class, AC75, AC40, AC50 / F50, AC72, Gitana 17, Corsair F27.
The small beach cats (Hobie, Hobie 16, Nacra 17, …) stay as they were.

## Controls

| | Keyboard | Pad |
|---|---|---|
| Walk onto / off the deck | Tab | — |
| Walk · sprint · crouch · jump | W A S D · Shift · Ctrl · Space | Left stick · — · — · A / Cross |
| Look | Mouse (Esc or M frees it, left-click takes it back, Alt holds it free) | — |
| Use what the dot is on | E | B / Circle |
| Leave the helm | E | B / Circle |
| Trim a sheet by hand at a winch | Mouse wheel (turns auto-trim off) | — |
| C | Cycles the camera views as before, and takes you off the deck | |

Helm keys, now the same on every boat (ManualHelm):

| | Keys |
|---|---|
| Steer | A / D, or ← / → |
| Power up / down (Full) · sheets in / out (Sport, Sim) | Shift / Ctrl, or ↑ / ↓ |
| Helm trim | [ / ] (Q / E no longer trim) |

Small cats with the crew in hand (CatamaranCrewController's manual crew): the crew keeps W A S D and Ctrl, so the
helm steers on ← / → and powers on Shift / ↑ / ↓. A / D and Ctrl no longer pull the crew into manual on their own.

## Stations (E)

| Station | What E does |
|---|---|
| Wheel / tiller | Sit at the helm and sail (helm keys live, mouse looks round). E again stands you up. After a tack the seat moves to the new windward wheel. |
| Autopilot | Toggles the autopilot (ManualHelm.Manual). |
| Jib furler | Rolls the jib away or out at 0.6 per second (SimControls.JibFurl). |
| Main / jib winch | Toggles auto-trim. Mouse wheel trims that sheet 3 % a notch and turns auto-trim off. |
| Foil cant (IMOCA, Cup boats, cats' daggerboards) | Cycles Auto → Windward up → Both down (new SimControls.CantHold). |
| Ride height (foilers) | Cycles normal → high → low (Rake 4 → 6 → 2, through the existing AutoRake ride target). |

## How it works

- `Runtime/Sim/DeckWalk/` is pure C# (no UnityEngine): `DeckLayout` (deck outlines, blockers such as the mast and
  coachroof, stations, an optional measured heightmap), `DeckLayouts` (one per class, built from BoatParams),
  `DeckWalkModel` (the walker, entirely in the boat's frame, fixed 1/120 s substeps, zero allocation) and
  `DeckInteraction` (the crosshair ray against stations, station actions, prompt strings).
- `Runtime/Presentation/DeckWalk/DeckWalkController.cs` attaches itself to any scene with a SimRunner. It runs after
  the CameraRig (order 60) and overrides the camera while you're on deck, using the same interpolated boat pose the
  boat is drawn with, so nothing slides or jitters at speed. `rollDamping` (default 0.6) takes part of the heel out of
  the view only. The first time you walk a class it measures the deck height from the boat's own meshes (temporary
  mesh colliders, removed straight after); turn off `measureDeck` to use the built-in flat outlines.
- No CameraRig edits. If you were in the FPV view, Tab switches the rig to Follow underneath and puts FPV back when you
  leave.
- Sim change: `SimControls.CantHold` (default Auto, so golden parity is unchanged; the full sim suite passes apart from
  the existing SteepSea hobie16 clamp failure).

Not done: crew-weight shift from where you stand, the baked boats' jib visibly furling (the sim's jib area does
follow), a pad button for Tab.

## Play-mode checklist

1. IMOCA, Ocean, 20+ kt true wind, reaching. Press Tab. You should stand behind the windward wheel with a white dot
   in the middle of the screen.
2. Walk from the cockpit to the foredeck and back (W, mouse to steer your view, Shift to run). The deck should stay
   still under you with no jitter while the boat heels and pitches. The mast and coachroof should block you, and
   the lifelines should stop you at the edge.
3. Ctrl crouches, Space jumps. Try the step up out of the cockpit.
4. Look at a wheel: the prompt reads "[E] Take helm". Press E. You should sit down smoothly and the hint line changes.
   Steer with A/D, power with Shift/Ctrl, [ ] trims. Tack: the seat should move across to the new windward wheel.
5. Press E: you stand up next to the wheel and the boat carries on at your helm trim. Control is never lost.
6. Look at the jib furler (bow) and press E: the jib should depower within a couple of seconds (speed drops). E again
   rolls it out.
7. At a jib winch press E (auto-trim off), then the mouse wheel: the jib sheet should move 3 % a notch.
8. Foil cant station: E to "Windward up", then "Both down"; the foil should follow within a few seconds.
9. Autopilot station: E toggles the autopilot (the toast says which).
10. Repeat 1–5 on AC75 (pods), F50 (net and hulls), Gitana 17 (floats) and Corsair F27 (tiller).
11. Press C on deck: you should leave the deck onto the next camera view. Tab on deck: back to the view you had.
12. Hobie 16: Tab shows "Deck walking is for the bigger boats". With the crew in hand, the crew keeps WASD;
    ← / → steer and Shift / ↓ power.
13. Esc while walking: the mouse is free and the menu works; click the game to take the mouse back.
