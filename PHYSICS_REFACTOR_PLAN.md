# Physics Refactor Plan: per-class weight, inertia and sailing feel

Status: **Phases 1–6 done** (see §10–§14). The harness passes; the Unity Test Runner and the F3 HUD still need a pass in the Editor.
Scope read: `Runtime/Sim/{FoilSim,BoatClasses,BoatParams,SimTypes,WaveModel,WindField}.cs`, `Runtime/Presentation/{SimRunner,BoatTuningPreset,BoatDebugHud}.cs`, `Tests/EditMode/*` (golden traces, physics gates, perf/alloc), and the sourced spec comments in the web build's `foil-lab-src/constants.js`.

---

## 0. Decisions needed from you

| # | Decision | Recommendation |
|---|----------|----------------|
| D1 | How to keep the 132 EditMode tests | **Add a `PhysicsModel.Legacy / Realism` switch.** Legacy stays byte-identical, so the web-parity golden traces still guard it. Realism gets its own gate suite. No existing expectation changes. |
| D2 | Hull hydrostatics | **Precomputed station section tables** (area and centroid against immersion and heel) in place of the 3×3 linear springs. These give real GZ curves, reserve buoyancy and surfing. |
| D3 | Where the absolute specs live | **Absolute specs stay in `BoatClasses.cs`**, because `FoilLab.Sim` has no UnityEngine and the tests need them without assets. Ten per-class `BoatTuningPreset` assets hold multipliers on top, picked automatically by class id. |
| D4 | Wind reference height | **TWS is the wind at 10 m, with a power-law shear profile (α ≈ 0.11 over open water).** A dinghy rig then sees about 85% of the shown TWS and the J-Class top about 110%. That is realistic, but it moves every polar, so recalibrating is part of Phase 5. |
| D5 | F50 | **F50 is not in the project.** Your brief names it, but the closest class here is the AC50. I treat F50 as out of scope unless you want it added as an 11th class later. |

---

## 1. Audit: where the current model flattens boat feel

The sim is a faithful 120 Hz port of `physics.js`. State lives in a level, heading-aligned frame: `U, Vy, W`, roll `Ph`/`P`, pitch `Th`/`Q`, yaw `Psi`/`R`. It uses semi-implicit Euler. Forces come from 6–9 hull spring points, segmented foils with ventilation, and two sails on a soft or wing polar. The foil model is the strongest part and stays. The hull, mass and wind models are where the classes blur together.

### 1.1 Mass, inertia, added mass
| Finding | Where | Effect on feel |
|---|---|---|
| Inertia is a set of hand-picked scalars (`Ipitch`, `Iroll`) that do not come from mass distribution. Several classes were scaled from the Hobie as "m × L²". | `BoatClasses.cs` per class | Mast height, keel depth and bulb mass do not affect how a boat rolls or pitches. |
| `Iyaw` is left out for 9 of 10 classes and defaults to `Ipitch + Iroll`. Only J-Class sets it. | `BoatParams.cs:20` | Yaw inertia is roughly right for the wrong reason. Wide cats get no extra yaw from beam. |
| Crew roll inertia is `m_c·lever²·0.8`. Crew pitch inertia (fore/aft position) is left out. | `FoilSim.cs:556` | Moving the crew fore/aft does not change pitch response. |
| **Added mass is the same for every class:** surge 1.05 m, heave 1.15 m, sway 1.6 m. Roll, pitch and yaw get none. | `FoilSim.cs:561–565` | A J-Class with a 9 m-chord keel gets the same relative sway added mass as a 49er. A **flying** AC75 still carries 60% sway added mass from a hull that is out of the water. |
| The Munk yaw moment is deliberately left out. | `FoilSim.cs:560` | The bow does not "want" to turn up when the boat skids sideways, so tacking and broaching feel too neutral. |
| Rigid-body cross-coupling is left out (gyroscopic `(I_yy−I_zz)qr` terms, and the Euler-rate kinematics past small angles). | `FoilSim.cs:567–577` | Small at normal heel. It shows up in roll-yaw coupling during bear-aways at 20–30° heel. |
| `BoatTuningPreset.totalMass` scales `Mass.Total` but leaves `Iroll`, `Ipitch` and `Crew` unchanged. | `BoatTuningPreset.cs:51` | Tuning mass silently changes the radius of gyration. (Existing bug.) |

### 1.2 Hydrostatics and stability
| Finding | Where | Effect |
|---|---|---|
| Buoyancy is linear springs at points on the keel line, with depth clamped at `Hull.Depth`. Fore/aft weights are fixed at 1.45 / 0.4 / 1.15 for every class. | `FoilSim.cs:366–395` | No section shape, so the centre of buoyancy never moves leeward with heel. The GZ curve is roughly `GM·sinφ` with no form-stability peak, no angle of vanishing stability, and no reserve buoyancy above the clamp. |
| **Buoyancy is always vertical** `(0, fy, 0)`. | `FoilSim.cs:387` | **No surfing**: a wave face cannot push the boat forward. Downwind wave-riding for skiffs and the IMOCA is missing. |
| Nothing models bow or deck immersion. Depth stops at `Hull.Depth` with no deck-wash drag. | `FoilSim.cs:381` | No nose-dive and no pitchpole risk for cats downwind. |
| Capsize is a hard switch at 70° heel that **freezes integration**. | `FoilSim.cs:558, 601` | No dynamic knockdown or recovery. A keelboat with an AVS above 100° "capsizes" at 70°. |
| Cats already get a sensible tipping point from hull spacing ±CentreZ. Monohull form stability comes from ±z side points carrying 13–20% of stiffness. | `BoatClasses.cs` | Cats are fine to first order. Monohulls are where this matters most. |
| Crew righting moment is physical, through the CG shift (`CgBoat`), with auto-hike for ILCA, 49er, 18ft and the IMOCA keel ram. | `FoilSim.cs:177–204, 298–304` | Good foundation. Keep it, and add trapeze-wire geometry and a reaction delay. |

### 1.3 Resistance and speed regimes
| Finding | Where | Effect |
|---|---|---|
| Wave-making is a **Gaussian hump**: `cw = base·ramp + hump·exp(−((Fr−Fr₀)/w)²)`, times the buoyant weight. | `FoilSim.cs:397–400` | Past the hump the coefficient **falls**, so a heavy displacement hull with enough power gets *easier* to push. There is no hull-speed wall. |
| Friction uses a constant `Cf` per class with no Reynolds dependence. Wetted area is a power law on point depth. | `FoilSim.cs:388–392` | A J-Class (Re ≈ 2·10⁸) and an ILCA (Re ≈ 5·10⁶) get hand-set Cf instead of ITTC-57. |
| `Fr` uses `Hull.Length`. That is LWL for J, IMOCA and 18ft, but LOA for ILCA (4.23 m against an LWL of 3.81 m). | `FoilSim.cs:361` | ILCA hull speed is about 6% too high. |
| Planing lift exists (Fr ramp, trim-dependent CL, scaled by wet fraction) for ILCA, 49er, 18ft and IMOCA. | `FoilSim.cs:401–413` | Reasonable. Keep it and tie it to the new wetted surface. |
| Foils: segment lift/drag, free-surface loss, flat-wing and surface-piercing ventilation, reverse flow, rudder stall drag, cant/retract, FCS ride control. | `FoilSim.cs:670–754` | **Strong. Keep it.** Missing: cavitation above about 40 kt (AC75), and splashdown is a time-window damping hack (`ReentryHeaveDamp/PitchDamp`) instead of an added-mass slam. |

### 1.4 Wind, sails, helm
| Finding | Where | Effect |
|---|---|---|
| Wind does not vary with height. Every rig sees the same TWS. | `FoilSim.cs:497–514` | A 50 m J-Class rig and a 6 m ILCA rig get the same wind, so wind gradient, twist and the "big rig powers up aloft" effect are all missing. |
| Apparent wind at the CE adds only the roll-rate term `P·(y_CE − y_CG)`. Pitch and yaw rates are ignored, and so is the wind's height. | `FoilSim.cs:649` | Porpoising and turning do not pump the sail. |
| Heel is a `cos φ` factor on force, not the effective-angle (Kerwin) correction `tan β_eff = tan β · cos φ`. | `FoilSim.cs:515, 660` | Heeled boats get the right magnitude but the wrong angle of attack, which hurts upwind in breeze. |
| The sail polar is smooth (sine to peak, linear post-stall, luff penalty), with auto-ease and twist depower. There is no stall hysteresis and no lift lag. | `FoilSim.cs:65–76, 517–526` | Good base. Gusts hit with no aerodynamic lag, so all classes respond at the same "instant" rate. |
| CE is a fixed boat-frame point rotated with heel, so it **does** move leeward. CLR emerges from the foils plus forward-weighted hull grip (`HullClrFwd`). | `FoilSim.cs:386, 647` | Weather helm with heel already partly emerges. `CeAftX` (−2.5 m for J-Class) is a balance fudge to retire. |
| Rudder stall exists (`StallDeg`, `RudderStallCd`). The TWA helmsman clamps itself under stall. | `FoilSim.cs:336, 740–744` | Rudder stall can only be reached on the tiller. That is fine, and it should stay that way. |
| Wind gusts are deterministic travelling cells (70–220 m, 0.85×TWS drift). | `WindField.cs` | Fine as-is. Gust "inertia" belongs in sail lift lag and rig response, not in the wind field. |

### 1.5 Allocation and stability (current)
- `Step` allocates nothing once warm (asserted for Hobie with waves). Two latent risks: `Out.Piercings` is created with capacity 16, but IMOCA has 20 segments. `WindField` is rebuilt whenever the seed changes, which is a control event rather than a per-tick cost.
- The NaN guard in `SimRunner.FixedUpdate` resets the boat. There is no substepping or impulse clamp. Stiff cases are heavy buoyancy points (J-Class `k = 1.76e6`) and FCS flap transients.
- Existing bug: `[ContextMenu("Reset boat")]` is attached to `PlayDemo()` instead of `ResetBoat()` (`SimRunner.cs:138`).

---

## 2. Compatibility and test strategy (D1)

```
FoilSim.Model : PhysicsModel { Legacy, Realism }   // set via ResetOptions / FoilLabSimSettings, default Legacy until Phase 5 sign-off
Step(dt) => Model == Legacy ? StepLegacy(dt) : StepRealism(dt)
```
- **`StepLegacy` is today's `Step` body moved unchanged** (same expression order). All 20 golden scenarios, `AdvanceAccumulator`, the course replays, takeoff demos and the 25+ `PhysicsGatesTests` keep passing with **no expectation edits**. Legacy remains the web-parity oracle.
- `StepRealism` lives in a new partial file, `FoilSim.Realism.cs`. It **reuses** `DoSeg`, ventilation, cant, ride control, crew geometry, the helmsman and `SailCoeffs`. It replaces the hull, mass, integrator and apparent-wind blocks.
- New `RealismGatesTests.cs` (about 35 cases, section 8), plus Realism versions of the existing polar bands so the new model still matches real-world polars.
- The in-game default switches to Realism (`FoilLabSimSettings.physicsModel`) only after you approve the Phase 5 calibration.
- Cost: two code paths to maintain. Legacy is frozen, and it can be deleted later with your approval once the web build stops being the reference.

---

## 3. The 6-DOF model inside `StepRealism`

Frame and state stay as they are (level heading frame: x along the heading, y up, z to starboard), so `SimOutput`, `SimToUnity`, the views, the HUD and the test harnesses need no changes. Generalised velocity `ν = [u, v_y, w, p, r, q]` (surge, heave, sway, roll, yaw, pitch), with moments taken about the CG.

### 3.1 Equations of motion
$$(\mathbf{M}_{RB} + \mathbf{M}_A(\text{regime}))\,\dot{\nu} + \mathbf{C}_{RB}(\nu)\nu + \mathbf{C}_A(\nu)\nu = \tau_{grav} + \tau_{hydrostatic} + \tau_{hull} + \tau_{foils} + \tau_{aero} + \tau_{slam}$$
- `M_RB = diag(m, m, m, I_xx, I_yy(yaw), I_zz(pitch))`, about the CG, recomputed whenever the crew or cant moves the CG.
- `M_A` is diagonal per DOF, plus one **sway–roll coupling term** `m_A,zφ`. A deep keel's added mass acts well below the CG, so a sideways push also rolls the boat. Each step solves the coupled 2×2 analytically and the rest as scalars. No matrix allocation.
- `C_RB`: centripetal terms `m·r·w`, `m·r·u` (already partly present) plus gyroscopic `(I_a − I_b)·ω_a·ω_b` for roll, pitch and yaw.
- `C_A`: Kirchhoff terms, **including the Munk moment** `N_Munk = (m_A,sway − m_A,surge)·u·w` (destabilising: the bow turns up when the boat slips sideways).
- Kinematics: proper Euler-rate transform `φ̇, θ̇, ψ̇ = T(φ,θ)·[p,q,r]`, using a clamped `1/cos θ`.

### 3.2 Inertia from mass components (Phase 2.1)
New `MassComponent { Kind, Mass, Pos (boat frame), Size (L, B, H) }[]` per class, with about 5–8 entries: hull shell (thin-walled box), deck/beams, mast (rod from base to top), boom and sails, keel fin and bulb, or foil arms and boards, crew, and engine/systems on the big boats.
$$I_{xx} = \sum_i m_i\big[(y_i - y_{CG})^2 + (z_i - z_{CG})^2\big] + I^{own}_{i,xx}\quad\text{etc.}$$
Thin-wall box: `I_own = m(b²+h²)/12`. Rod about its own centre: `m·L²/12`. Crew and bulb are point masses. The sum is validated against radius-of-gyration bands. Phase 2 measured `k_pitch / L ≈ 0.31–0.36` and `k_yaw / L ≈ 0.21–0.37` on the waterline length (J-Class `k_pitch` ≈ 0.25 LOA). The rig aloft dominates roll, so `k_roll` runs 0.4–1.0 × beam and is gated as `0.25·B < k_roll < 0.35·mast height`; the ship-style `0.35–0.45 B` rule leaves the mast out. It is computed at Reset and patched incrementally as crew and cant move (each a single point-mass term). The old scalars stay as Legacy-only fields.

### 3.3 Hydrodynamic added mass, from the geometry the sim already has (Phase 2.2)
Each term is scaled by its **immersed fraction every step**, so a foiling hull sheds its added mass automatically:
- **Appendages** (from `DoSeg`'s immersed segment area): a plate moving normal to itself has 2-D added mass `ρπc²/4` per unit span. A 3-D low-aspect correction gives `m_A = κ(AR)·ρπc²/4·s` with `κ = AR/√(1+AR²)`. Vertical segments add to sway, roll (× depth²) and yaw (× x-lever²). Horizontal wings add to heave and pitch.
- **Hull** (from the station sections in section 4): strip theory gives `heave a₃₃ ≈ Σ C_v·ρπ(b_wl/2)²·Δx` and `sway a₂₂ ≈ Σ C_h·ρπT²/2·Δx`. Pitch and yaw take the same strips × x². Surge `a₁₁ ≈ 0.03–0.05 m` (displacement), going to 0 as the boat leaves the water.
- `M_A` is low-pass filtered (τ ≈ 0.05 s) so a sudden change in immersion cannot pump energy into the system.
- **Slam term** `τ_slam = −(dM_A/dt)·ν` (momentum of entrained water). It applies on immersion increase only, clamped, and replaces the Legacy `ReentryTime` damping window.

Measured in Phase 2: J-Class sway ≈ 1.05 m (the 9 m-chord keel alone is ≈ 0.7 m), heave ≈ 0.74 m; dinghies and skiffs sway 0.5–0.7 m, heave ≈ 0.6 m; a flying AC75 keeps only its foils' share. The earlier 0.3–0.5 m estimate for the J-Class was too low: a deep, long keel moves a lot of water sideways.

### 3.4 Integration and stability (Phase 2.3)
- External tick unchanged: `1/120 s` `FixedUpdate`, NaN/Inf guard and reset in `SimRunner`.
- Inside one tick, **semi-implicit Euler with implicit damping**: velocity-proportional terms (buoyancy damping, hull lateral grip, roll aero damping) are solved implicitly, `ν⁺ = (ν + dt·F_ext/M_eff)/(1 + dt·c/M_eff)`, so heavy-and-stiff (J-Class) and light-and-stiff (Nacra) both stay stable.
- **Adaptive substeps (1–4)**: `n = ceil(dt·ω_max / 0.35)` where `ω_max = max √(k_eff/M_eff)` over heave, pitch and roll, plus a foil-load trigger when `|ΔF_foil|/(m g) > 0.5` per tick. Substeps re-run the force pass on the same preallocated buffers.
- **Impulse clamp**: per tick `|Δu|, |Δw|, |Δv_y| ≤ 6 g·dt` and `|Δω| ≤ α_max·dt`, with `α_max` from class inertia. The clamp is counted in the telemetry, so a clamp firing is visible instead of silently masking a bug.
- The 70° capsize freeze goes. Capsized becomes a state (`|φ| > AVS` and the mast is in the water), and the dynamics keep running with mast and sail immersion drag.

### 3.5 Zero allocation
All tables (stations, section lookups, mass components, substep scratch) are sized in `Reset`/`BuildSegs` as `double[]` and structs. No LINQ, lambdas, boxing, `foreach` over interfaces, or string work in `Step`. `Out.Piercings` capacity is set to the segment count at `BuildSegs`. A Realism alloc test covers **all 10 classes**, with waves and gusts on.

---

## 4. Hydrostatics, stability, hull resistance (Phase 3)

### 4.1 Station-section buoyancy (D2)
- Per hull, **7 stations** along the LWL. Each station holds a parametric section (beam at waterline, deadrise, flare, freeboard), built at Reset into a lookup table `A(d, φ), ȳ(d, φ), z̄(d, φ)`: 16 immersion levels × 19 heel angles, stored flat in a `double[]` and read bilinearly.
- Per station per tick, one `Waves.HeightAt` sample (7 for a monohull, 14 for a cat, compared with 6–9 now). The force is `ρ g A Δx` at the section centroid. The CB moves leeward with heel, so **form stability, the GZ peak and the AVS emerge** from geometry plus the ballast CG.
- **Froude–Krylov direction**: buoyancy acts along the local surface normal. The along-hull slope comes from neighbouring station heights at no extra sampling cost. This gives **surfing**: a wave face pushes the hull forward.
- **Reserve buoyancy and deck immersion**: sections keep displacing up to the sheer. Above the sheer, deck-wash drag `½ρV²·C_D≈1.0·A_deck` acts at the station. A bow station submerging while running produces nose-down torque plus drag, which is the **pitchpole** mechanism for cats and skiffs.
- Heave damping is radiation-style, `b₃₃ = 2ζ√(k₃₃·(m + a₃₃))` per station, keeping the existing `BuoyZeta` idea but driven by real added mass.

### 4.2 Class righting-moment behaviour (what the geometry must produce)
| Type | Classes | Mechanism | Gate |
|---|---|---|---|
| Ballasted keelboat | J-Class, IMOCA (keel centred) | Low CG (lead keel or bulb) plus a wide waterline. GZ rises to a peak at 50–70°, and the AVS is large. | J: AVS ≥ 100°, GZ peak 50–75°. IMOCA (centred keel): AVS ≥ 110°. Canting to 38° adds about 78 kN·m. |
| Multihull | Hobie 14/16, Nacra 17, AC50 | Form stability from hull spacing. Peak when the windward hull lifts (about 8–15°), then a steep fall to AVS ≈ `atan(hull spacing ÷ CG height)`. | Peak angle within 8–15°, AVS within ±5° of the geometric formula. A flying hull is stable only with crew or trim. |
| Foiling monohull | AC75 | Canting ballast arms (1.35 t each) plus leeward foil lift. | Static RM with arms set vs. arms down. Flying heel held within ±3° by the FCS. |
| Dinghy / skiff | ILCA, 49er, 18ft | Small hull form stability. The crew moment dominates and is dynamic: hike or trapeze lever × cos φ, crew height dropping with heel, reaction delay 0.3–0.6 s, trapeze wire angle limit. | ILCA: boat-only AVS 60–90°. Crew RM ≈ ILCA 0.75, 49er 3.3, 18ft 7.3 kN·m at 0° heel. |

### 4.3 Hull resistance by regime
- **Friction**: ITTC-57, `C_f = 0.075/(log₁₀Re − 2)²`, with `Re = u·LWL/ν` and wetted area from the sections. Each hull gets a form factor `(1+k)`: about 1.1 for a slender cat, 1.2 for a keelboat.
- **Wave-making (displacement)**: residuary resistance `R_r = Δ·g·C_R(Fr, SR)`, with slenderness `SR = LWL/∇^{1/3}`. `C_R` follows a smooth monotone fit: `∝ Fr⁴` below Fr 0.3, a steep rise from 0.35 to 0.45 (**the wall**, around `1.34√LWL_ft`), then a plateau. Heavy, low-SR hulls (J-Class SR ≈ 5) hit a hard wall. Slender cat hulls (SR ≈ 9–11) have a small hump. Fit constants come from published Delft-series trends. No hump falls back down.
- **Semi-planing and planing**: the existing planing lift is kept, but dynamic lift **unloads the station buoyancy**, which cuts wetted area and the displacement-weighted `R_r`. That gives the visible "break free" past the hump for ILCA, 49er, 18ft and IMOCA.
- **Foiling**: keep `DoSeg`. Add a cavitation lift-loss ramp when the cavitation number `σ = (p_atm + ρgh − p_v)/(½ρV²)` falls below the section's `−C_p,min`, which matters for the AC75 above about 40 kt. **Splashdown** comes from the slam term (section 3.3) plus re-wetted friction and deck-wash: a hard deceleration with no scripted damping window.

---

## 5. Wind, sails, helm balance (Phase 4)

- **Shear**: `V(h) = V₁₀·(h/10)^α` with α = 0.11 (sea), or about 0.14 on lake maps (taken from the map profile). Sails are integrated over **3 height bands** (foot, CE, head) with per-band apparent wind, which gives twist and wind gradient for free.
- **Apparent wind at a point**: `V_A(r) = V_T(h) − (V_CG + ω × (r − r_CG))`, using full ω (roll, pitch and yaw rate). Gusts keep coming from `WindField` cells, sampled at the rig position.
- **Effective angle under heel**: `tan β_eff = tan β_A·cos φ`, and the force is resolved in the heeled sail plane (replacing the bare `cos φ` factor).
- **Lift lag (gust feel)**: first-order lag on sail CL with `τ = k·c̄/V_A` (k ≈ 2–4 chords). A big soft J-Class sail reacts in about 0.5–1 s and a wing in about 0.1–0.2 s. Stall hysteresis means reattachment needs α to fall about 2° below the stall angle.
- **Depower**: keep auto-ease (sheet), and add a flattening proxy (cunningham/vang) that cuts `ClMax`, `KInduced` and CE height as heel rises past the class target. The wing classes keep their `DepowerDeg` twist.
- **CoE / CLR**: CE comes from area-weighted sail centroids per band, and it moves leeward with heel automatically. CLR emerges from appendage and hull-strip lateral forces. `CeAftX` is retired in Realism. The designed lead (CE ahead of CLR, about 5–15% LWL) goes into the class data.
- Gates for this phase: keelboat **weather helm** of 2–6° at 15–25° heel. **Rudder stall** (tiller) at low speed: yaw rate saturates and speed bleeds. **Tacking**: the J-Class loses 30–50% of its speed and completes the tack from 6 kt. Cats stall in irons if they enter below a class threshold.

---

## 6. Per-class presets (Phase 5, D3)

- `BoatClasses.cs` gains the absolute Realism data per class: `MassComponent[]`, LWL, section shape, CE/CLR lead, form factor, cavitation flag, shear exponent override. It lives in the Sim assembly with no UnityEngine dependency, and all tests can read it.
- `BoatTuningPreset` gains Realism multipliers (inertia, each added-mass axis, `C_R`, lift lag, shear α, crew reaction). Defaults stay neutral, so `DefaultTuningPreset_IsNeutral` still holds.
- Ten assets go in `Assets/FoilLab/Resources/BoatTuning/{id}.asset`. `SimRunner` picks the one for the active class on `Build` and `SetBoatClass`, and a manually assigned asset still wins. They stay live-tunable in Play Mode through `Revision`.
- Fix while there: `ApplyTo` scales the crew and component masses together with `totalMass`.

---

## 7. Boat classes in the project: real-world parameters

Sources are the sourced comments in `foil-lab-src/constants.js` (class associations, builders, World Sailing). *Italics* = code value that differs from the published figure, or a figure to verify in Phase 5. Hull speed = `1.34·√LWL_ft`. It only binds the displacement monohulls; slender cat hulls and planing or foiling hulls go well past it.

| id | Class | Hull regime | Sailing displacement (kg) | LWL (m) | Beam (m) | Draft (m) | Mast (m) | Upwind SA (m²) | Righting source | Hull speed (kt) |
|---|---|---|---|---|---|---|---|---|---|---|
| `hobie` | Hobie 14 Turbo | Slender twin hull, J/Z/T foil kit | 179 (111 boat + 68 crew) | ≈4.2 (LOA 4.27) | 2.34 | ≈0.25 hull | ≈7.4 | 13.6 (10.4 + 3.2) | Hull spacing ±0.92 m + 1 trapeze | 5.0 (n/a) |
| `hobie16` | Hobie 16 | Slender twin hull, displacement | 213 code (145 + *68: single-hander; usually sailed two-up, ≈275*) | ≈5.0 | 2.41 | ≈0.25 (no boards) | 8.1 | 19.1 (13.94 + 5.12) | Spacing ±1.005 m + 1–2 trapezes | 5.4 (n/a) |
| `nacra17` | Nacra 17 MkII | Twin hull, passive foiling (curved boards, T-rudders) | 271 (141 + 130) | 5.25 | 2.59 | ≈1.05 boards | ≈9.2 | 18.65 (14.65 + 4.0) | Spacing ±1.115 m + 2 trapezes | 5.6 (n/a) |
| `ilca` | ILCA 7 | Displacement → semi-planing monohull | 138 (59 + 79) | *3.81 (code uses LOA 4.23)* | 1.39 | 0.79 board | 6.45 | 7.06 | Hiking: 79 kg × 0.95 m ≈ 0.75 kN·m | 4.7 |
| `49er` | 49er | Planing skiff | 280 (125 + 155) | ≈4.6 (LOA 4.99) | 1.93 hull / 2.9 wings | ≈1.4 board | 8.2 | 21.2 (16.1 + 5.1) | 2 trapezes from ±1.45: ≈3.3 kN·m | 5.2 |
| `skiff18` | 18ft Skiff | Planing skiff | 430 (175 + 255) | 5.49 (LOA 9.25 with sprit) | 1.86 hull / racks ±2.1 | ≈1.4 board | 10.3 | *29.3 (code No. 1 rig; verify against current No. 1 rigs)* | 3 trapezes: ≈7.3 kN·m | 5.7 |
| `imoca` | IMOCA 60 | Planing scow + foils (C/J) + 38° canting keel | 8 500 (≈3 000 bulb + fin) | ≈17.6 (LOA 18.28) | 5.7 | 4.5 | 27.3 spar | 300 (170 + 130 J2) | Canting bulb ≈78 kN·m + form + foil lift | 10.2 |
| `ac75` | AC75 | Foiling monohull (canting T-arms, FCS) | 6 900 (incl. 700 crew, 2 × 1 350 arms) | ≈20.7 LOA (hull flies) | 5.0 | *foil tip 2.8 below keel line (code)* | 28.5 | 230 (145 + 85) | Canting ballast arms + leeward foil | 11.0 (hull-down only) |
| `ac50` | AC50 | Foiling wing catamaran (L boards, FCS) | 2 400 (incl. 550 crew) | 15.0 | 8.48 | *2.2 below keel line (code)* | 23.6 wing | 130 (102 wing + 28 jib) | Spacing ±3.9 m: ≈71 kN·m + crew ≈22 kN·m | 9.4 (n/a) |
| `jclass` | J-Class *Rainbow* (JH2) | Heavy displacement keelboat | 170 000 (JCA: 166.9 t) | 27.4 | 6.4 | 4.62 | 49.5 masthead | 920 code (JCA 911) | Lead-keel pendulum (CG below the hull points) + ≈25 crew on the rail | 12.7 |

Phase 5 also produces the derived quantities for each class (component masses, `k_xx / k_yy / k_zz`, GM, AVS, `M_A` per DOF, natural roll/pitch/heave periods) as a generated table. Every number in it will be traceable to `BoatClasses.cs`.

---

## 8. Verification plan (Phase 6)

New `RealismGatesTests.cs` (all classes unless noted):
1. **Statics**: floats at the drawn waterline (±4 cm small boats, ±10 cm big boats). GZ peak angle and AVS inside the section 4.2 bands.
2. **Natural periods ordering and bands**: `T_roll(J) > T_roll(IMOCA) > T_roll(AC75) > T_roll(dinghies)`, and the same for pitch, with absolute bands set from the computed `k` and GM.
3. **Inertia sanity**: radii of gyration inside the section 3.2 bands. Mass components sum to `Mass.Total`.
4. **Added mass**: a flying AC75 below 25% (heave) and 50% (sway) of its hull-down added mass. J-Class sway added mass 0.6–1.6 m, heave 0.5–1.0 m.
5. **Hull-speed wall**: J-Class at 25 kt TWS, 110° TWA: steady speed ≤ 1.15 × 12.7 kt, and the time to reach 90% of steady speed ≥ 20 s.
6. **Planing break-out**: 18ft and 49er at 20 kt TWS reach above 2.5× hull speed. The drag-vs-Fr curve has a hump, then falls per unit lift.
7. **Surfing**: an IMOCA or 49er running in JONSWAP gains speed on wave faces (positive correlation between speed and surface slope).
8. **Pitchpole risk**: Hobie 16 downwind with the crew forward in steep seas buries the bow (deck-wash on a bow station). With the crew aft it does not.
9. **Polars**: every existing `PhysicsGatesTests` speed, heel and rudder band, re-run in Realism.
10. **Helm**: weather helm bands, rudder-stall bleed, `Irons`, `ManualTack` and J-Class tack speed loss.
11. **Gust response**: heel-rate peak lag J-Class > IMOCA > dinghy. No capsize in the standard gust script except the documented cat case.
12. **Robustness**: 60 s at `waveAmplitude = 4` for every class with no NaN/Inf, and an impulse-clamp count below a threshold. Two runs give bit-identical output (determinism).
13. **Zero alloc**: `GC.GetAllocatedBytesForCurrentThread() == 0` over 600 warm steps per class (Realism, waves and gusts on). `SimRunner.FixedUpdate` is profiled in Play Mode with the `FoilLab.SimStep` marker.
14. **Cost**: measure the Legacy per-step baseline first, then hold Realism to ≤ 2× Legacy per step (substeps included) at worst case.

Plus: the full existing suite (132) passes untouched in Legacy, and the build compiles with zero errors.

**HUD (`F3`)** additions, written into preallocated `char` buffers so the HUD does not churn the GC: regime (displacement / semi-planing / planing / foiling, from Fr and flight); heel; leeway; AWA/AWS at the CE; CE–CLR longitudinal offset in m and %LWL; rudder angle with a **STALL** flag; added-mass ratio `m_A/m` (sway and heave); substep count and clamp hits; GZ readout at the current heel. The existing CoM/CoE rays stay, and a CLR marker is added.

---

## 9. File plan (Phases 2–6)

| File | Change |
|---|---|
| `Runtime/Sim/SimTypes.cs` | `PhysicsModel` enum; `ResetOptions.Model`; new `SimOutput` diagnostics (regime, CE/CLR offset, `m_A`, substeps, clamp hits, GZ) |
| `Runtime/Sim/BoatParams.cs` | `RealismParams` (mass components, sections, LWL, lead, form factor) |
| `Runtime/Sim/BoatClasses.cs` | Realism data for all 10 classes |
| `Runtime/Sim/FoilSim.cs` | `Step` → dispatcher; the current body moved unchanged to `StepLegacy` |
| `Runtime/Sim/FoilSim.Realism.cs` *(new)* | `StepRealism`, integrator, substeps, clamps |
| `Runtime/Sim/Realism/MassProperties.cs` *(new)* | Inertia from components, added mass |
| `Runtime/Sim/Realism/HullSections.cs` *(new)* | Section tables, station buoyancy, resistance |
| `Runtime/Sim/Realism/RigAero.cs` *(new)* | Shear, banded apparent wind, lift lag, effective angle |
| `Runtime/Presentation/BoatTuningPreset.cs` | Realism multipliers; mass-scaling fix |
| `Runtime/Presentation/SimRunner.cs` | Model selection, per-class preset lookup, `ContextMenu` fix |
| `Runtime/Presentation/BoatDebugHud.cs` | Section 8 readouts, CLR marker |
| `Resources/BoatTuning/*.asset` *(new, 10)* | Per-class presets |
| `Tests/EditMode/RealismGatesTests.cs` *(new)* | Section 8 gates |

Order of work: Phase 2 (mass, added mass, integrator, using the Legacy hull so the change is isolated) → 3 → 4 → 5 → 6, running the full suite after each phase.

---

## 10. Phase 2 log

- `PhysicsModel { Legacy, Realism }` on `FoilSim.Model` / `ResetOptions.Model` / `FoilLabSimSettings.physicsModel` (switchable in Play Mode, default Legacy). Legacy is bit-identical: every golden trace passes at its original tolerance.
- `FoilSim.Realism.cs`: inertia from `RealismParams` mass split (thin-shell hulls, platform, mast rod, sail, appendage centroid, J-Class lead), crew and AC75 arms as moving point masses, recomputed each step about the live CG. Added mass from hull strips (heave `C_v·Δ` share, sway `ρπT²/2`) and from every immersed foil segment (`m·n·nᵀ` on all six axes plus sway–roll coupling), filtered with τ = 0.05 s. Integrator: Kirchhoff terms with added masses, Munk moment, gyroscopic coupling, implicit damping, coupled sway–roll solve, Euler-rate kinematics, slam on re-entry, adaptive 1–4 substeps, 6 g impulse clamp.
- **Munk share `MunkK = 0.3`, not 1.** The Legacy hull grip is already biased forward (`HullClrFwd`), which carries most of the same destabilising moment. Above about 0.5 the IMOCA can no longer hold 45° TWA after a tack.
- The helmsman reads the Realism yaw inertia (rigid + added). Hobie 16: `SwayCh = 0`, since its lateral-plane struts already stand in for the hulls.
- Natural periods (Legacy → Realism): J-Class roll 7.3 → 8.1 s, pitch 2.9 → 3.0 s; AC75 roll 3.7 → 5.7 s; IMOCA roll 2.9 → 4.1 s; cats roll 1.0–1.4 → 1.3–1.7 s.
- The 70° capsize freeze is still there; it is replaced in Phase 3, together with the GZ curve.
- Tests: `PhysicsGatesTests` runs under both models (all bands hold in Realism); new `RealismGatesTests` (10). `BoatTuningPreset` gains `inertia` / `addedMass` multipliers, and `totalMass` now scales crew and inertia too.

## 11. Phase 3 log

- `FoilSim.Hull.cs`: each hull is cut into `Stations` (7) section slices (V/U/flat shape via `SectionQ`, `ChineK`, `Flare`; bow taper; `TransomK`). Each section is clipped at Reset against every heel 0–180° (5° steps) and 25 immersions, giving area, centroid, wetted girth and waterline breadth. The step uses one wave sample per station plus table lookups, with no allocation.
- **Sizing:** the beam is the class `HalfBeam` (cats default 0.06·L per hull, monohulls 0.45·beam). A canoe-body depth is solved so she floats at the Legacy waterline (`RestDraft`), and the hull slides fore and aft so the LCB sits under the CG. Every class carries 1.000 of her weight at rest. Ride matches Legacy within 2 cm (plus the cat heel pivot), trim within 2°.
- **Righting arm:** buoyancy acts at the section centroids, so GZ comes from shape and CG. Keelboats peak at 40–90° and keep it past 110° (J-Class ≈ 1.9 m at 90°). Cats peak by 10–20° and are gone by ~65°. Dinghies and skiffs vanish at 60–80°. Contact depth is the deepest point of the heeled section.
- **Resistance:** ITTC-57 friction on the wetted girth × (1 + `FormK`). The residuary wall is `g·s⁶/(1+s⁶)`, s = Fr/0.45, with height `0.25·(5/SR)^1.5·(B/L)/0.25` (fuller, beamier hulls make bigger waves). Planing hulls shed `PlaneBreak` (0.85) of it on the plane; planing lift ∝ (wet share)^`PlaneWetPow`. `DynLift` (IMOCA only) restores Legacy's dynamic hull lift, weighted forward. There is deck-wash drag and green-water weight over a buried bow. Waterline roll damping comes from the heave damper spread across the waterline breadth.
- Lateral grip keeps the Legacy distribution and depth, measured to the class keel line.
- **Capsize:** latched past 80°, cleared below 30°. The dynamics never freeze. A rig in the water drags, and that drag is solved implicitly (a capsized 49er in steep seas was clamping every step). Crew move with `CrewTau` 0.45 s. Foil cavitation cuts lift once σ < 0.25 + 0.8|CL|.
- **Per-class calibration:** ILCA `ResidK` 0.75, `PlaneWetPow` 1.8; 49er and 18ft `ResidK` 0.6; IMOCA `ResidK` 0.7, `FormK` 0, `PlaneWetPow` 0.8, `DynLift` 1; J-Class `ResidK` 0.6, `SwayCh` 0.6; beam: Hobie 16 / Nacra 0.27, AC50 0.90.
- **Gates:** `FloatsAtItsDesignWaterline` (replaces the 1 cm ride-parity check), cat periods Froude-scaled from a 5 m cat (an AC50 is 15 m). `StiffBoatGetsSubsteps` now stiffens with `InertiaK`, since the waterplane is geometric now. New: `RightingArmShapedByHullType`, `DisplacementWallVersusPlaning` (J-Class 80–115 % of 1.34√LWL in 25 kt; ILCA > 1.6× on the plane), `KnockDownFlagsCapsize_KeelboatRightsHerself`, `FoilCavitatesFastAndShallow`.

## 12. Phase 4 log

- `FoilSim.Aero.cs`: each sail is a triangle from its foot to its head, with the class CE at the centroid, cut into 3 height bands. Each band sees TWS·(h/10 m)^0.11 plus its own motion, V_CG + ω × r (roll, pitch and yaw). The flow is resolved in the heeled sail plane (Kerwin, `tan β·cos φ`), replacing the `cos φ` force factor. Trimmers take 80 % of the steady shear twist out (`TwistMatch`, ≤ 12°). AWA-trimmed rigs (wings, foilers) trim to their own middle band.
- **Lift lag:** Wagner split. Half of a lift change is immediate; the rest arrives over `LiftLagChords` = 1 mean chord of travel. The lag restarts when a sail fills on its new side. At 3 chords the J-Class took ~6 s to refill after a tack and stalled in irons.
- **Stall hysteresis:** a separated band reattaches only 2° below stall and holds 0.8·ClMax meanwhile. Past the class heel target, a soft rig twists off its head (`FlatK`, upper bands first).
- **CE / CLR:** `CeAftX` is not used in Realism. The designed lead is class data, `RigLeadX`: J-Class +1.5 m (Legacy needed +2.5), Nacra +0.3 (it was porpoising), Hobie 14 +0.15.
- **Sail power:** Legacy's ClMax 1.3 saw the wind at the rig, while Realism sees the 10 m wind (3–4 m rigs get ~0.9 of it). `SailClK` 1.3 brings soft rigs to VPP-level CL (~1.7). The AC50 wing keeps 1.0: it is drag-limited and its rig sits above 10 m.
- Heeling to windward, the crew come in off the wire (`CrewInDeg` 5°, fully in 15° later, through `CrewTau`). Kerwin makes a windward-heeled sail luff, so without this a dumped Hobie went over to windward.
- **Measured:** J-Class weather helm 3–5° at 14–22° heel (Legacy ~1°). Gust t90 J-Class 0.56 s, IMOCA 0.33, ILCA 0.14, AC50 wing instant. ILCA tiller 40° turns only 1.4× faster than 20° and bleeds 1.9 kt in 3 s. J-Class tack keeps 40 % of its speed (Legacy 34 %), across in 21 s (Legacy 23), and still completes from 6 kt (Legacy stalls).
- **Realism bands loosened** (Legacy unchanged): H14 Z-foil pitch ≤ 2.5° (2.3), and H14 classic yaw ≥ 15.5 kt (16). Heel-limited beach cats are ~3 % slower in the same 10 m wind, because shear lifts the heeling arm.
- **Not achieved:** "cats stall in irons below a threshold" does not emerge with the autopilot helmsman (it always gets through, in both models). Only the tiller-driven `Irons` gate covers it.
- **Gates:** `ShearPowersTallRigs_StarvesShortOnes`, `GustLiftBuildsOverChords_BigSoftSailsLag`, `StalledSailReattachesOnlyWhenEasedBelowStall`, `KeelboatCarriesWeatherHelmWhenHeeled`, `RudderStallsAtBigAngles_BleedsSpeed`, `JClassTackCostsSpeed_ButCompletesFromSixKnots`. Harness: 192 pass, 2 skipped (as at baseline). Zero allocation holds for every class.

## 13. Phase 5 log

- The class data in `BoatClasses` (`RealismParams` per class, §11–§12) is the absolute physics. Presets only nudge it (D3).
- `FoilLab.Sim.TuningMultipliers` holds the tuning logic, with no UnityEngine dependency, so the harness tests it. `BoatTuningPreset.ApplyTo` maps the asset's fields onto it. It always rebuilds from `BoatClasses.Create`, so applying it twice never compounds.
- **New Realism multipliers:**
  - added mass: global, plus surge, heave, sway, roll, pitch and yaw (sway–roll coupling uses √(sway·roll));
  - hull: residuary C_R, form factor (1 + k), surf push, planing wet exponent;
  - sails: sail lift, lift lag, shear α, stall hysteresis, flattening, rig-lead offset;
  - crew reaction time.
  - `heaveDamping` also scales the Realism `HeaveZeta`.
  - All are read every step, so Play-Mode edits act live.
- **Fixes:** `totalMass` now scales the AC75 cant-arm mass together with the crew and inertias. A null class `Iyaw` stays null. A neutral sail tuning keeps the class's own polar object.
- `Resources/BoatTuning/{id}.asset` ships for all ten classes, all neutral. `SimRunner` loads the active class's asset on `Build` and `SetBoatClass`; an asset assigned in the Inspector still wins. `SimRunner.Tuning` exposes the one in effect.
- **Tests:**
  - `NeutralTuning_LeavesEveryClassBitIdentical` (all ten classes, Realism, applied twice);
  - `Tuning_ScalesFromTheClassBaseline_NeverCompounds`;
  - `ResiduaryTuning_MovesTheDisplacementWall`;
  - Unity-side: `EveryClassHasANeutralTuningAsset`.
  - Harness total: 123 pass, 2 skipped (24 golden, 39 gates × 2 models, 23 Realism gates).

## 14. Phase 6 log

- **HUD (F3):**
  - Shows: model; heel; regime and Fr; GZ at the current heel; CE–CLR offset in m and % LWL; CE height; rudder angle with a STALL flag; sway and heave added mass over m; residuary and friction drag; wetted area; substeps and clamp hits; CAPSIZED.
  - Draws a blue CLR marker at the waterline.
  - The text is rebuilt at 5 Hz with allocation-free number formatting.
- **New `SimOutput` fields** (Realism only, zeroed in Legacy):
  - `CeX` and `ClrX`: the centres of pressure of the sail and hydro side forces, m forward of the CG.
  - `Gz`: hull buoyancy righting arm, positive when it rights her.
  - `RudderStall`.
- **Defect found and fixed: the Hobie 16 pitchpoled.**
  - She pitchpoled in 15 kt on a flat-water beam reach within 4 s. Legacy hid this with a spring waterplane 4.5× stiffer than real hydrostatics.
  - The other cats are carried by their foils, and `PhysicsGatesTests` has no H16 band, so nothing caught it.
  - Cause: rocker (0.18 m) ≥ rest draft (0.179 m) and a parabolic plan shape. The waterline was short and fine-ended, giving 224 N·m/° of pitch stiffness, about a third of a real H16.
  - Fix, in class data with two new Realism shape parameters: `RockerK` 0.4 (most of the banana rocker sits above the waterline), `BreadthPow` 4 (full-ended waterplane), `TransomK` 0.7, `ChineK` 0.4 with `Flare` 1.5 (the flared bow gains volume as it buries), and `RestDraft` 0.25 m (real hull draft).
  - Result: 630 N·m/°. 14.4 kt in 15 kt at 90°; 18.8 kt in 20 kt at 120°, no capsize. She rides 7 cm deeper than Legacy, a documented allowance in `FloatsAtItsDesignWaterline`.
- **Measured:**
  - Cost per step, Realism vs Legacy (waves on): 0.97–1.63×, total about 1.15×.
  - J-Class in 25 kt at 110°: 13.5 kt against a 12.7 kt wall; 90 % of speed after 34 s.
  - 49er and 18ft in 20 kt at 110–130°: 3.7–4.0× hull speed, planing.
- **New gates:** `BeachCatSailsHardReaching_WithoutPitchpoling`, `JClassMeetsHerWall_AndTakesHerTime`, `SkiffsPlaneOff`, `RealismCostsAtMostTwiceLegacy`, `HudDiagnosticsReadTrue`.
- **Already covered by earlier gates** (§8 items):
  - statics and GZ (1); periods (2); inertia (3); added mass (4);
  - polars under both models (9); helm and tack (10);
  - gust lag (11, as lift t90 rather than heel-rate peak);
  - steep sea, clamp count and determinism (12);
  - zero allocation for all classes with waves, gusts and shifts (13).
- **Not gated, and why:**
  - Surfing (7): in the standard JONSWAP chop the waves are short against an IMOCA (+0.2 % mean speed with surf push) and a 49er run is dominated by capsizes. It needs a long-swell sea state.
  - Pitchpole with the crew forward vs aft (8): in steep seas the H16 goes over either way, and in moderate seas the difference is within run-to-run scatter.
  - An ILCA with 30° of helm does not stall her rudder in a turn: the yaw rate and stern slip keep the blade under 13°. The stall gate holds her straight instead.
- **Harness:** 128 pass, 2 skipped (24 golden parity unchanged, 39 gates × 2 models, 28 Realism gates). Unity-side code (HUD, preset, SimRunner, `EveryClassHasANeutralTuningAsset`) compiles only in the Editor: run the Test Runner there.
