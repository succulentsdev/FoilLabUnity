# SailingSim.UI — design spec & setup

Code: `Assets/FoilLab/Runtime/SailingSimUI/` (namespace `SailingSim.UI`, own asmdef; only `Bridge/` knows FoilLab).
All UI is **built in code** from the ScriptableObjects, so there is no hand-made canvas hierarchy to break or merge-conflict.
Unity 6000.3 · URP 17 · uGUI + TextMeshPro · Input System.

## 1. Design spec

**Palette**

| Role | Hex | Use |
|---|---|---|
| Navy (scrims, fades) | `#070D18` | top/bottom gradients, pause dim |
| Glass | `#0C1626` @ 74% | panels, 1px border white @ 14% |
| Glass hi | `#172A44` @ 88% | hover fill |
| Text | `#F2F6FA` | primary |
| Text dim / faint | `#8FA3BC` / `#566B85` | labels / hints |
| **Accent** | `#22D3EE` (hi `#7BE8F8`, ink `#042A33`) | SAIL, active tab/card, bars, sliders |
| Semantic | Good `#3DDC97` · Warn `#FF8A3D` · Danger `#FF5C6C` | stbd/ride, skimming/difficulty, port/quit |

**Type** (Liberation Sans by default; assign a brand font to every controller's *Font* field — Inter, Rajdhani, Titillium)

| Level | Size | Style |
|---|---|---|
| Speed numeral | 140 | Bold, decimal at 56% |
| Boat / venue name | 54 / 40 (auto-fit) | Bold |
| Button / tab | 17–30 | Bold, +2.5…8 tracking |
| Body | 18–22 | Regular, dim |
| Eyebrow label | 12–15 | Bold, caps, +3.5 tracking |

**Motion** (`UIAnimator`, unscaled time): panels fade+slide 0.45 s EaseOut with 70 ms stagger; hover 1.035× / press 0.965× with overshoot release; boat swap slides old out (0.35 s) and new in (0.75 s) while the camera dollies; stat bars fill 0.6 s; HUD fade 0.35 s.

**Layout** — canvas 1920×1080, Scale With Screen Size; `UICanvasScaleFit` matches height on ≥16:9 (ultrawide just reveals width) and width on narrower screens. Everything anchors to edges.

```
BOAT TAB
┌──────────────────────────────────────────────────────────────┐
│ ● FOIL LAB        [ BOAT ] VENUE & CONDITIONS  SETTINGS      │
│ ┌────────────┐                                               │
│ │SELECTED    │            (live 3D boat, orbiting)           │
│ │AC40        │                                               │
│ │stat bars x4│                                               │
│ │chips, desc │                                               │
│ └────────────┘                                  summary line │
│ drag/scroll hint                                              │
│ ‹ [card][card][card][card][card] ›              [  SAIL  › ] │
└──────────────────────────────────────────────────────────────┘
VENUE TAB: venue cards bottom-left, ┌Conditions panel┐ right:
 name/location/tags · [CALM][BREEZE][HEAVY] · wind kt · dir · wave · time of day
HUD (bottom centre):  [AWA dial] [   12.4 kt  FOILING   ] [heel icon | sheet | ride]
                      hints bottom-left (F1) · pause top-right · H hides all
PAUSE: dim + centred card: RESUME / RESTART / CHANGE BOAT-VENUE / SETTINGS / QUIT
```

## 2. Scripts

| File | Role |
|---|---|
| `Data/BoatProfileSO`, `VenueProfileSO` | content; add asset → card appears |
| `Data/SailingSession` | static hand-off (Boat, Venue, Conditions) to the game scene |
| `Data/ISailingHUDData` | HUD data contract + `DemoSailingHUDData` |
| `Data/SailingSettings` | PlayerPrefs options (master volume applied to `AudioListener`) |
| `Core/UIAnimator`, `UIButtonFx`, `UIKit`, `UIInput`, `SettingsPanelView`, `UICanvasScaleFit` | tweening, widgets, procedural sprites |
| `Menu/BoatShowroomController`, `MainMenuController` | 3D stage + menu |
| `HUD/SailingHUDController`, `PauseMenuController` | in-game |
| `Bridge/FoilLabHudAdapter` | `SimRunner` → `ISailingHUDData` |
| `Editor/SailingSimUISetup` | menu `SailingSim ▸ UI` one-click setup |

## 3. Editor setup

**Fast path** (new empty scene `MainMenu`, add to Build Settings):
1. `SailingSim ▸ UI ▸ 1 - Create Sample Profiles` (5 boats from FoilLab classes, 3 venues).
2. `SailingSim ▸ UI ▸ 2 - Build Main Menu Scene Objects`. Press Play.
3. On the `MainMenu` object set **Fallback Game Scene** (or `sceneName` on each venue) to enable SAIL.
4. In your sailing scene: `SailingSim ▸ UI ▸ 3 - Add HUD + Pause To Scene`. Set Pause **Menu Scene Name** to `MainMenu`.
5. Game scene reads `SailingSession.Boat / Venue / Conditions` on load.

**Generated hierarchy** (for reference)
```
MainMenu (MainMenuController)
 └ MainMenuCanvas  [Overlay, sort 10, CanvasScaler 1920x1080]
    └ Root: Scrim_Top, Scrim_Bottom, TopBar(Brand,Tabs,Indicator), SpecCard, BoatCarousel,
      VenueCarousel, ConditionsPanel, SettingsPanel, Launch(SailButton,Summary), Hint, FadeOverlay
Showroom (BoatShowroomController) ─ ShowroomStage / Slot_* / Bob / model
ShowroomCamera (Camera, Solid Color, FOV 38)   Sun (Directional)   EventSystem (auto-created)
SailingUI (SailingHUDController, PauseMenuController, FoilLabHudAdapter)
 ├ SailingHUDCanvas [sort 5]: Cluster(AwaPanel, SpeedPanel, TrimPanel), Hints, PauseButton
 └ PauseCanvas [sort 100]: Scrim, Vignette, Card(Main, Settings)
```

**Showroom tips**
- Camera: Clear Flags *Solid Color*, remove any Cinemachine Brain; the controller drives position/rotation. Enable Post Processing on the camera for bloom/colour grading.
- Water: assign your water plane's renderer; set *Wave Height Property* / *Water Color Property* to the material's property names (skipped if missing). Empty = a plain placeholder plane.
- Sky: use a Procedural Skybox so the rotating sun lights it; or Solid Color (tinted by venue + time).
- Boats: set `showroomPrefab` (visual-only model) plus `modelScale/Offset/Euler`, `cameraDistance`, `cameraTargetHeight`. Without a prefab a placeholder hull is shown.
- Shaders can read global `_SailingWind` (x,y = wind dir, z = knots, w = wave height).

**TextMeshPro**: Window ▸ TextMeshPro ▸ Import TMP Essential Resources once. For `°` and `·` make sure the font asset includes Latin-1 (default dynamic LiberationSans does).

**HUD wiring**: implement `ISailingHUDData` on any component and drag it into *Data Source*, or call `hud.SetDataSource(x)`. With no source it shows animated demo data. `FoilLabHudAdapter` has `invertAwaSign` and a `sheetRange` to calibrate.

## 4. Known limits
- Pause backdrop is dim + vignette; true blur needs a URP Full Screen Pass material (slot provided: *Backdrop Blur Material*).
- Not yet opened in the Unity editor/play mode: the assemblies compile clean, but layout was never viewed. Expect a pass of pixel nudging.
- Existing UI Toolkit menu/HUD (`FoilLabMenu`, `FoilLabHud`, `FoilLabTelemetry`) are untouched; disable them when using this UI.
- `FoilLabHudAdapter`: AWA radians and heel/sheet mappings are assumptions from `SimOutput`; verify in play.
