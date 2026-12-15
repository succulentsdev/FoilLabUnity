# Sailborne local hull fluid implementation plan

## Objective

A hull moving through a wave should raise an attached shoulder, draw down the surface behind it, shed travelling waves and produce spray where the shoulder breaks. A dry hull supplies no water. A stopped hull in flat water adds no continuous disturbance. Preserve the spectral sea, existing sailing controls and 120 Hz integration. The first implementation is a one-way local perturbation model. Reserve the term two-way coupling for a measured reaction on the boat.

## 1. Measure each hull in the simulation

- Sample 33 sections per hull, stern to bow, including independent ama and catamaran geometry. Express horizontal positions in web coordinates (Unity X, negative Z). Store submerged cross-sectional area in m², wet half-breadth and station interval in metres, water-relative surge, sway and downward velocity in m/s. Preallocate all arrays.
- Use the same keel, section law and wave time as the simulation. Compare integrated volume against the existing heel-clipped hydrostatic tables in FoilSim.Hull.cs at rest, heel and trim. Flag approximations, especially deck immersion and asymmetric sections. Do not add a second buoyancy force.
- Inspect port and starboard independently. For a rolling cat the two vertical velocities should differ. At lift-out the entry area, source and spray must go to zero while already shed waves propagate.

## 2. Evolve the near field on the GPU

- Keep WakeWaveSimulator for the 120 m wake. Add a boat-following 24 m square of 512² cells on supported desktop hardware. Cell width is 46.875 mm. Two RGBAHalf targets take 4 MiB before driver overhead. Store residual elevation, horizontal velocity and foam. Preserve the current world-space field when the window shifts by integer cells. Clear on teleport, reset or boat swap.
- Start with linear shallow-water continuity and momentum, using an effective layer depth rather than chart depth. Local cross-section changes supply the divergence source. Use signed sources for entry and recovery. Split the simulation clock into stable steps according to cell width and gravity-wave speed. Avoid interpolation paths across teleports. Limit catch-up work during frame stalls.
- Transport foam, damp grid noise and absorb outgoing waves before the window edge. Clamp invalid/extreme data. Keep the previous wake path available on unsupported hardware. No blocking GPU readback.
- Check signed integrated source and field volume in calm water. A translating hull should leave no permanent water mountain. Compare centerline and beam cuts at two resolutions. The height field cannot represent overturning or entrained air directly.

## 3. Render one surface

- Use one world-space transform for vertex elevation, lighting gradients, reflection distortion and foam. Taper local influence before the sponge. Avoid summing two full hull pressure fields. Retain the offshore wake and fine bow lip. Preserve foil/rudder disturbances and debug modes.
- Inspect mesh sampling at the stem. The grid cell size is independent of the water mesh. If the radial mesh cannot resolve a shoulder, refine the displaced mesh locally before increasing shader contrast. Compare displacement-only, normal-only and full frames.
- Capture low leeward, helm, aerial and chase views at noon and sunset. Check wave motion across window shifts and look for seams during tight turns.

## 4. Couple spray and returning water

- Use section throughput (area × relative surge plus entering waterplane × closing velocity) to bound the flow at each bow. Divide that flow among attached wave, sheet and droplets. Derive launch velocity from pressure head and cap kinetic energy by incoming relative flow.
- Track detached beads under gravity, wind and drag. Compare the CPU ballistic trajectory and shader trajectory. For full local-field interaction, advance droplets on the GPU against the combined displaced surface, deposit their momentum and foam into nearby cells and remove them once. Avoid reading an entire texture back to CPU.
- Add a budget view for incoming m³/s, airborne mass, landing mass and dissipated energy. End the test with no persistent airborne mass. Check that frame rate changes do not change emitted mass.

## 5. Two-way reaction, behind an experimental switch

- Derive pressure on wetted panels from the residual surface and normal velocity. Integrate force and moment about the simulated CG. Exclude hydrostatic pressure and incident waves already handled by FoilSim. Separate the existing empirical wave-making drag from friction before replacing any component.
- Prototype asynchronous compact force reductions and timestamp each sample. Discard stale results on reset. Measure latency, power and phase at 30/60/120 rendering fps. Prefer a fixed-step CPU counterpart for deterministic gameplay if readback timing changes the trajectory. Keep replay and multiplayer independent of GPU timing.
- Compare baseline and coupled resistance curves, free heave decay, turning radius, pitch response, hull lift and re-entry. Reject energy gain in a calm unpowered coast-down. Do not make feedback the default until validated against measured hull data.

## 6. Verification matrix for a later Unity session

Use identical controls, time, wave seed and camera across comparisons. Record flat water at rest, 3/6/10/15 kt when attainable, head seas, beam seas, tack, hard turn, single-hull flight, re-entry, pause/resume, boat swap and teleport. Include San Diego and Coeur d’Alene. Compare local field enabled and disabled. Log GPU dispatch cost, CPU section cost, peak residual height, volume drift, allocations and frame-time percentiles. Target 1440p at 60 fps on the chosen desktop. Treat all numerical settings as initial engineering values until measured.

Implementation and validation are separate. This session is code-only. No Unity execution, visual result, measured performance or physical validation is implied.

## Integration notes for the first pass

- EnvironmentView.localHullWater selects the new path. It runs on the existing realistic wave path when the device passes the desktop quality check and supports compute and writable ARGBHalf. Turn it off to compare the wide wake alone. The existing small-device heuristic includes game windows under 700 pixels on the shorter side.
- LocalHullFluid uploads two consecutive sets of hull sections and sweeps them over substeps. The effective layer is 0.8 m, with a target Courant number of 0.58 and up to ten substeps per frame. FoilLabLocalFluid.compute stores height at cell centers and velocities on the positive cell faces. Its section forcing approximates a moving body, with a virtual closure at a finite transom. The model has no solid voxel interior, overturning surface or exact mass conservation.
- WaterRealistic combines the local field with the wide wake and attached bow lip. The wide wake stores foil and hull elevations together, so substituting local elevation near a hull can attenuate nearby foil waves. Inspect this on a foiler before expanding the corridor. Dec 15: the corridor now covers the whole wet hull plus a handover behind the stern, and outside it the local height is no longer added on top of the wide wake (LocalWideHandover, Docs/HDRP_WAKE.md). Wake Diagnostics → oldLocalOverlap restores the older sum.
- The second pass partitions throughput between attached film, spray parcels and retained flow. GPU Exchange and ResolveExchange remove launched volume and return it on sampled local contact with horizontal momentum and a vertical-impact foam term. An expired or overwritten slot settles outstanding volume quietly at its last tracked location if still in the window. Quiet returns are tracked separately in the slot ledger. An out-of-window parcel, reset, sponge, fixed-point rounding or height clamp can still change total field volume. The CPU fallback uses base-sea height. CPU live-slot volume includes already landed GPU slots until retirement.
- Enable EnvironmentView.showHullFluidBudget for an overlay. Each asynchronous sample covers one rendered frame, taken at most every 0.25 simulation seconds. The signed hull source excludes spray transfers, transport and damping. Final field volume includes them. The energy estimate uses 1025 kg/m³. This is a diagnostic, not a closed conservation proof.
- SimRunner.experimentalHullPressure defaults off. It enables a deterministic vertical pressure approximation using each wetted realism section’s relative vertical velocity and a relaxed pressure head. It offsets some existing heave damping. Net force, moment and power are in HullPressureDiagnostics. It does not sample the rendered residual field or replace surge resistance.

## Comparison with the supplied Dynamic Water Physics 2 notes

The following scope is the sailing hull and water interaction. It excludes engine, flooding and general-purpose rigidbody tooling. These are design correspondences, not measured accuracy.

| Capability | Correspondence | Sailborne implementation |
|---|---|---|
| Immersed shape and buoyancy | Partial | Heel-clipped section tables versus submerged triangles. The 33 wake samples use a separate section approximation. |
| Water-relative motion | Close | Hull and foil queries use wave motion. Audit the current reference frame independently. |
| Skin resistance | Close | ITTC-57 with form correction. |
| Added mass and Munk moment | Close | Realism mode includes immersed strip and foil terms plus yaw coupling. |
| Radiation damping | Close | Per-section heave damping produces moments through the point of application. |
| Entry slam | Partial | Increasing added mass during downward re-entry versus growing wet area per face. |
| Pressure and suction | Partial | Section forces and empirical resistance without a general per-face suction law. |
| Shared base sea | Close | Ocean sampling and rendering cooperate on the main wave field. |
| Hull-generated disturbances | Partial | GPU local and wide fields versus a shared fixed-step ripple provider. |
| Self-wake and nearby vessel response | Missing from local field | The pressure approximation does not feed generated elevations, normals and velocities back to other objects. |
| Dispersive local wake | Missing from local field | The constant-depth linear grid differs from the wavelength-dependent ripple field described in the notes. Base ocean dispersion is separate. |

Prioritize a fixed-step shared disturbance sampler for height, slope and orbital velocity. Start with a second passive buoy as a receiver, then introduce the boat’s own disturbance with force accounting. Test resistance, trim and energy before replacing the existing residuary drag. Compare source and buoyancy section volumes before deciding whether triangle geometry is warranted. No execution or performance validation has been done for this pass.
