# Wake particles: critique, architecture, performance, and QA

Status: design and verification plan for branch `wake-particles-2026-12-16`,
updated against the working tree on 2026-12-16. The FFT/Gerstner host
binding, the hybrid particle mode (section 5), and the three-layer Voronoi
spiderweb (section 2.6) are implemented in code. Nothing in this document
is a claim that the system has been seen running in Unity. Counts, timings, and frame costs below are budgets and targets to
measure on Grant's machine, not measured results. Grant's matched
before/after viewing is the acceptance gate, not a passing check count.

Scope guardrails carried into this plan:

- Do not touch `Assets/FoilLab/Runtime/Sim/`, `SpectralOcean.cs`, or
  `FftOceanUpload.cs` for this work. The drawn sea and the ridden sea stay
  the same state.
- No VFX Graph. The project has no VFX Graph package, and the earlier
  bow-wave blueprint already cut it.
- Legacy mode stays intact and selectable until Grant approves the new look
  from matched captures. No silent default flip.
- Foam must read as density with dark pores, not as a smooth alpha gradient.
  That is the whole point of the change.

## 1. Critique summary: why the current wake reads wrong

Findings consolidated from the 2026-12-14 bow diagnosis, the 2026-12-15
realism-swarm wake and bow critiques, and the 2026-12-16 Pixel Lab
reference review.

1. **Right outline, wrong interior.** The wake cone opens near Kelvin's
   19.47 degrees, but the interior is a smeared white field. Real foam is
   near-binary: dense white where aerated water overlaps, dark ocean pores
   where it does not. A gradient texture cannot produce pores, so the trail
   reads as paint, not water.
2. **The centre is filled when it should be dark.** Behind a planing or
   semi-planing cat hull there is a dark trough between the two hull wakes
   and inside the V. Filling the whole V white is the single most
   recognisable "game wake" tell in the current look.
3. **Too many systems draw the same stem water.** Five systems have drawn
   the bow/stem region at once (wake wave field, local hull fluid, wake
   mask lace, analytic bow ridge, bow sheet ribbon). Each was tuned against
   the sum of the others, so none can be tuned alone, and overlaps double
   brightness, notably in the 10-30 m band aft where mask and field meet.
4. **The bow sheet is a translucent ribbon.** A smooth film launching at a
   capped speed (about 1.25 m/s in the audited build) while whisker
   droplets left the same lip at about 6.9 m/s. Film and spray disagreed
   about the same water, and the ribbon read as plastic, especially against
   low sun.
5. **Foam dies too fast and uniformly.** About 1 s of foam life against a
   real 2-4 s of bright foam and a much longer bubble tail. Uniform fade
   makes the trail end in a visible line instead of thinning into lace.
6. **Size laws saturate near 12 kt.** Bow crest height peaked around 12 kt
   and then shrank as the hull lifted, exactly where a Hobie 16 at
   12-15 kt should throw its biggest sheet. The QA speeds in this plan
   (3.5, 8, 12, 15 kt) straddle that failure on purpose.
7. **Foam albedo near unity with no suppression.** White foam with no
   Fresnel, SSS, or glint control blows out at grazing angles and in
   reflections. Reference foam albedo is nearer (0.82, 0.87, 0.92) linear
   than 1.0.
8. **Hidden work.** The hollow-V lace was bypassed while its ribbon still
   uploaded roughly 0.5 MB/frame, and the bow sheet mesh uploaded roughly
   512 KB/frame before the live-wing-only cut. Any replacement must be
   cheaper to feed than what it replaces, and must not upload when hidden.
9. **Failed approaches stay failed.** Displacing the ocean mesh at the bow
   (lumpy), smooth gradient trails (glowing cyan ribbons), and naive
   CPU particle emitters (cotton balls floating over troughs) are all
   already disproven on this project. The design below is shaped to avoid
   all three failure modes: particles are projected onto the sea surface,
   coverage falls off by density, and simulation is GPU-resident.

What is *not* being thrown away: the V-wave displacement, the transverse
wavelength law `lambda = 2 * pi * U^2 / g` (2.1 m at 3.5 kt, 10.8 m at
8 kt, 24.4 m at 12 kt, 38.1 m at 15 kt), the hollow-V far trail ownership,
the contact-line adhesion collar at the hull, and the cyan aerated
underlayer. Those are correct physics-shaped pieces. The particles replace
the *white foam* and the *sheet film*, not the wave field.

## 2. Architecture

Two GPU particle pools, one compute shader, two indirect draws. No CPU
particle loop, no per-frame managed allocation, no GPU readback.

### 2.1 Pools

| Pool | Cap (Ultra) | Role | Motion |
|---|---:|---|---|
| Foam | 40,000-60,000 | Surface foam lace, churn, V bands, stern wash | Born at hull/wake sources, advected slowly, projected onto sea + wake height each frame |
| Splash | 15,000-25,000 | Bow sheet droplets, rooster tail, slam crown, strut spray | Ballistic with drag, gravity, kill on sea contact |

Caps are pool sizes, not alive targets. Alive count is set by emission
rate times life (section 3) and should sit well under cap at low speed.
A pool that is always full is a bug: it means emission is overwriting
young foam or the speed law is wrong.

### 2.2 Simulation

- One `ComputeShader` with spawn, update, and indirect-args kernels.
  Foam and splash can share the shader with separate buffers and kernels;
  they must not share a struct layout, because foam needs age/seed/size
  while splash needs velocity.
- Ring-buffer allocation: a spawn cursor advances by the frame's spawn
  count and wraps. Oldest slots are overwritten first. No free list, no
  compaction pass, no atomics in the hot path beyond the cursor.
- Spawn parameters (emitter positions per hull, rates, spread, initial
  velocity, speed/Froude drivers) are passed as a small constant buffer
  updated once per frame. Preferred: GPU-side spawn from emitter
  parameters, so the only CPU-to-GPU traffic is a few hundred bytes of
  uniforms. If CPU-side spawn records are used instead, cap the upload at
  the spawn count (about 600 records/frame worst case, roughly 19 KB at
  32 B/record) and use a partial buffer update, never a whole-buffer
  `SetData`.
- Deterministic per-particle hash from spawn index and seed. Survival,
  size jitter, and LOD thinning all read the same hash, so a particle
  does not flicker between frames or change identity when the camera
  moves. No `Random` calls per frame on CPU.
- Foam height: sampled in compute as base sea plus wake displacement
  plus a small surface lift, anchored to the drawn sea, not to physics
  height (which includes the boat's own wake through a mistimestamped
  readback and would double-count it). The binding and fallback order
  are section 2.5. No readback anywhere in the path.
- Splash kill: a band around mean sea level scaled by `_OceanAmp`
  (section 2.5), not the local wave face. No conversion into foam;
  droplets simply die.

### 2.3 Rendering

- `Graphics.RenderMeshIndirect` with a unit quad, one draw per pool.
  Two draw calls in the main view. No `MeshRenderer` per particle, no
  instanced material property blocks rebuilt per frame.
- Foam quads lie flat on the surface, oriented to the local wave normal
  (or to world up with normal-based shading if normal sampling is too
  dear). Camera-facing foam reads as cotton balls; flat foam reads as
  lace. This choice is not negotiable for the look.
- Splash quads face the camera and stretch along velocity. Small
  (0.01-0.03 m), bright, short-lived.
- Foam fragment: opaque disc with discard-based binary edge and a
  two-scale Voronoi spiderweb interior (section 2.6): bright strands
  and junctions, dark or discarded pores, age erosion, no alpha
  gradient. Coverage falloff comes from particles dying, thinning, and
  pores opening, not from alpha fading.
- Depth test on, depth write off for both pools. Render after the water
  surface, before mist/transparent spray. No sorting: alpha-clip foam
  does not need it, and sorting 60,000 particles is how this gets slow.
- No shadow casting. Foam receives the same sun/ambient treatment as the
  water shader, including cloud attenuation if the water applies it, so
  foam does not glow under a cloud shadow.
- Reflection: foam draws on layer 0 so it appears in the planar
  reflection; splash draws on the owner's no-reflect layer and stays out
  of the mirror by design. `EnvironmentView` runs the optics update after
  the particle dispatch/draw so the mirror sees this frame's pools.
  Whether the foam actually lands aligned in the mirror, and at what
  cost, is still a capture question (sections 6 and 8). Foam must not be
  written into depth prepass or refraction buffers unless a capture
  proves it is needed.

### 2.4 Relationship to existing systems: mode B is a hybrid

The shipped shape is not particles replacing the legacy wake outright.
Mode B layers particles over a suppressed legacy wake, and the two pools
are independent: foam alone suppresses the shader's white foam, splash
alone dims the sheet and the legacy CPU spray, and either pool can be
unsupported or gain-zero while the other carries its half of the look.
`EnvironmentView.ApplyParticleModes` is the one place that owns every
mode-coupled gain.

- Foam mode sets the global `_WakeParticleMode = 1`. In
  `WaterRealistic`, the merged wake-field plus bow-breaker white foam
  (`wakeFoam`) is scaled to a 15% residual (`1 - 0.85`), as gap fill
  where particles thin out, and suppressed again in the centre trough
  lane (`FL_TroughLane`) to roughly 2% in the core, so the lane stays
  dark under the particles. The Voronoi lace filler (section 2.6)
  max-composites over that residual. Deliberately untouched: cyan
  aeration (`wakeAir`, which the filler also feeds), contact foam and
  the contact-line collar, whitecap/streak/shore/intersection foam,
  crest shading, and all displacement and slopes. Legacy mode is
  multiplication by 1.0 on every one of these scales.
- Splash mode sets `BowSheetView.Gain = 0.25`: the sheet ribbon is
  dimmed under the droplets, not switched off. It also thins the legacy
  CPU spray that would otherwise double the droplets: whisker spray
  (`BowSprayGain`) to 0.15 and event bursts (`EventSprayGain`) to 0.5.
  Splash emission itself follows the film flow, not the dimmed ribbon
  gain; hiding or dimming the ribbon must not starve the emitters.
- `WakeMaskView` far hollow-V lace stays as the far-field filler beyond
  particle range (section 4), with max-composite against particle foam
  where they overlap, never additive.
- Emitter drivers come from the existing `HullEmitter` / `HullFx` /
  `BowCoupling` waterline and slam signals. No new probe rig. One slam
  law feeds one burst; the audited build had three detectors counting one
  plunge up to 3x, and particle bursts would make that triple-count
  visible as a triple crown.
- Hull flying / foiling: bow emitters shut off as the hull leaves the
  water, spray source moves to piercing struts/rudders. A foiling boat
  dragging a displacement V is a known failure from the critique and a
  specific QA check below.
- The residual fractions (15% wake foam, 0.25 sheet, 0.15 whisker, 0.5
  event) are starting guesses, not tuned values. The capture matrix
  (section 6) has to judge double-brightening where residual and
  particles overlap, especially the 10-30 m band aft and the bow lip.

### 2.5 FFT / Gerstner sticking (compute and host binding implemented, unverified in Unity)

`WakeFoamParticles.compute` sticks foam to the base sea plus wake height:
`y = _OceanY + Dy(q) + wake(X)`, where the particle's prescribed displaced
web xz `X = (world.x, -world.z)` and `q` is recovered by inverting the
horizontal displacement `q + Dxz(q) = X` (quasi-Newton with the D/N-texture
Jacobian on the FFT path, fixed-point on Sea/legacy and near folds,
6 iterations, 1 mm stop, cold start `q = X`; the 48-byte particle has no
warm-start field). Wake height is sampled at the displaced `X` with
`WaterRealistic`'s uv/fade, never at `q`. Spacing is 0 (full surface);
bow ridge and the local hull field are not included, so foam inside the
hull span can sit off the drawn surface by that local height.

Gated by the host uniform `_SeaStickOn`: unset/0 keeps the old flat + wake
behaviour exactly, so an unwired host never reads zeroed wave arrays. The
host binding is now wired. `EnvironmentView` assigns
`_particles.FftUpload = _fftUpload` after that frame's
`_fftUpload.Update(...)` and before `WakeParticleView.Push`, and
`WakeParticleView.BindSea` binds, every frame, before `CSEmit`/`CSUpdate`:

- Wake globals `_WakeHeightTex`, `_WakeFoamTex` (field-spawn rejection
  sampling), `_WakeGridParams`, `_WakeHeightScale`, re-bound explicitly
  because globals do not reliably reach compute, with a 1x1 dummy for
  any texture never published.
- Sea/legacy arrays copied from `WaterUniformDriver`, the same floats
  `EnvironmentView` feeds the water material, so there is no material
  readback and no allocation: vector arrays `uSeaA[32]`, `uSeaB[32]`,
  `uSeaEnv[4]`, `uWaveA[14]`, `uWaveB[14]`; vectors `uSeaCfg0`,
  `uSeaCfg1`, `uSeaCfg2`, `uGridOffset`; float `uTime`. Shelter globals
  `uWaveAtten`, `uWaveAttenXf`, `uWaveAttenOn` are re-bound the same way.
- FFT: `FftOceanUpload.Apply(cs, kernel)` for both foam kernels
  (textures `_FftD0_0 _FftD0_1 _FftD1_0 _FftD1_1 _FftN0_0 _FftN0_1
  _FftN1_0 _FftN1_1`, plus unused `_FftS2_0/_FftS2_1`, and `uFft[7]`).
  With no FFT upload, `uFft` is bound as zeros and the FFT textures as
  the dummy, so no SRV is unbound and the fallback flags select
  Sea/legacy.
- Then `_SeaStickOn = 1` and `_OceanY = 0` (mean sea level; the base
  sea's `Dy` is added in the kernel). In flat mode `_OceanY` is the
  persisted stern height instead.

One deliberate exception: if an FFT ocean is drawn
(`waves.Ocean != null`) but `FftUpload` is null, `BindSea` leaves
`_SeaStickOn = 0` and foam sticks flat plus wake height, rather than
sticking to Gerstner arrays the water is not drawing. A capture session
that sees foam floating or sinking through FFT crests should check this
path first.

Fallback mirrors `WaterRealistic`: FFT (`uFft[0].x > 0.5`, cascades 0+1;
detail cascade 2 never displaces), else SeaField Gerstner
(`uSeaCfg2.w > 0.5`), else legacy 14-slot Gerstner x `FL_WaveAtten`
(physics shelter fade, not drawn `shoreK`; skipped if `uWaveB[0].w == 0`),
else flat. Splash does not stick to the sea at all: its kill is a band
around mean sea level (`_OceanY = 0`, `_OceanAmp` from `SeaCfg[10]`,
floored at 0.01 m), so droplets die near the drawn surface on average,
not on the local wave face. This closes the binding question in section 8;
the per-frame cost of the binding and any visual claim remain unproven
until captured on Grant's machine.

### 2.6 Voronoi spiderweb: three layers, one look to prove

Foam structure now comes from a warped Voronoi web at three scales.
Each layer is binary in spirit: bright F2-F1 strands and junctions, dark
pore centres, no smooth alpha gradient. They are separate networks in
separate frames, so whether they read as one foam or as three stacked
patterns is a capture question, not a code-reading question.

1. **Placement and advection (`WakeFoamParticles.compute`).** Band and
   field placement decide where foam is born; a two-scale warped
   Voronoi network then decides the lace it gathers into. Coarse cell
   1.7 m (`_VoronoiCell`), fine cell 0.32x (about 0.54 m), in the water
   frame `q = xz - _DriftVel * _Time`, domain-warped so strands meander
   and travel with the drift. Spawn points snap toward the nearest
   strand (3 gradient iterations, displacement capped per kind: 0.20 m
   shoulder, 0.32 m stern, 0.50 m field-born, so a shoulder particle
   cannot be pulled across the dark trough), with a bias toward
   junctions; anything still in a pore is born weak and small rather
   than deleted, and junction births are stronger and larger. In
   `CSUpdate`, a capped velocity pulls particles onto strands and a
   tangential drift gathers them toward junctions. Age erosion is a
   weight shift, not a rescale: the fine scale fades as
   `exp(-age/2.4)`, strand width narrows, and curl plus an off-strand
   leak disperse old foam. `_VoronoiStrength < 0` disables every term
   and restores pre-Voronoi behaviour; unset/0 selects 1, which is what
   the host currently leaves it at.
2. **Disc interior (`WakeFoamPoint.shader`).** Each foam disc carries
   its own two-scale warped web in disc space, rotated and seeded per
   particle so overlapping discs interleave instead of aligning, and
   the pattern travels with the disc rather than swimming through it.
   Coarse borders are the bright spiderweb strands, cell interiors are
   pores that darken toward the pore colour, vertices widen into
   junctions, and a finer web subdivides the pores. Age erodes it:
   cells enlarge, strands break segment by segment, and a growing
   share of pore cells opens outright (discard, revealing the water and
   its lace filler beneath). Material defaults: `_VoronoiStrength = 1`
   (0 restores the plain disc), `_VoronoiScale = 4.4`,
   `_VoronoiWarp = 0.55`. The web is LOD-gated by projected size
   (smoothstep over roughly 7-20 effective px); below that the 18-cell
   search is skipped and an age-erosion mean darkening stands in.
3. **Water filler (`FL_VoronoiLace` in `FoilLabWake.hlsl`, called from
   `WaterRealistic`).** Discrete discs alone read as dots on bare
   water, so the water between them gets the same structure: a warped
   web at roughly 0.43 m, 0.17 m, and a 0.08 m micro breakup, driven by
   the wake's eroded density and youth (the bow breaker counts as fresh
   dense water, so the lip gets filler too). Strands and junctions
   max-composite into `wakeFoam` over the 15% residual, pore interiors
   max into `wakeAir` so cyan aeration fills them, and dark pore
   centres dim the composite (`col *= 1 - 0.38 * laceDark`). It is
   suppressed in the trough lane, evaluated only in particle mode
   within 260 m, and fades out over 140-260 m, handing back to the far
   mask lace. Legacy mode never evaluates it.

Failure modes to judge in captures: honeycomb regularity if the warp is
too weak, a visible double web where disc interiors and water filler
disagree, moire or crawling where the filler or disc web is near pixel
size, pores closing into a white carpet in fresh churn, and strands
reading as drawn lines instead of foam rafts at grazing angles. Cost
to measure: the compute-side Voronoi search in spawn and update, the
disc fragment search where LOD lets it run, and the filler in the water
fragment shader out to 260 m. None of the three has a measured cost yet.

## 3. Counts and coverage math

### 3.1 Emission and life

Alive count `N = rate * life`. To hold the Ultra foam pool near 50,000
alive with a 5 s bright-foam life needs 10,000 spawns/s, about
167/frame at 60 fps. Splash at 20,000 alive with a 0.8 s mean life needs
25,000 spawns/s, about 417/frame. Those are the worst-case spawn rates
the ring buffer and spawn kernel must absorb without a hitch; typical
alive counts should be lower (see 3.3).

Life targets, from the critique and the Pixel Lab translation:

- Bright foam: 4-6 s (was about 1 s). Survival by stable hash,
  `P(alive) = exp(-age / tau)` with tau near 5 s, so the trail thins
  into lace instead of ending at a line.
- Bubble/aeration tail: 12-18 s in the underlayer shader, not as
  particles. Particles carrying the whole tail would need the pool
  spent on nearly invisible foam.
- Splash: 0.5-1.0 s ballistic, set by launch velocity and gravity, not
  by a timer alone.

### 3.2 Trail geometry at QA speeds

Trail length is speed times foam life. V half-angle 19.47 degrees,
`tan = 0.354`. At 5 s life:

| Speed | m/s | Trail length | V width at end | V triangle area |
|---:|---:|---:|---:|---:|
| 3.5 kt | 1.80 | 9.0 m | 6.4 m | 29 m2 |
| 8 kt | 4.12 | 20.6 m | 14.5 m | 150 m2 |
| 12 kt | 6.17 | 30.9 m | 21.8 m | 337 m2 |
| 15 kt | 7.72 | 38.6 m | 27.3 m | 526 m2 |

Foam does not cover the triangle. It covers the two divergent bands, the
transverse crest lace, and the stern churn: roughly 15-25% of the
triangle at speed, less at 3.5 kt where the wake is mostly a glassy peel
with foam only at the stems and stern. Working band areas: about
50-85 m2 at 12 kt, 80-130 m2 at 15 kt, 25-40 m2 at 8 kt, under 10 m2 at
3.5 kt.

### 3.3 Coverage

A foam particle of diameter `d` covers gross area `pi * d^2 / 4`.
With random placement over band area `A`, expected coverage is
`1 - exp(-N * pi * d^2 / (4 * A))` (Poisson overlap).

- `d = 0.05 m`: one particle covers 0.00196 m2. 50,000 particles cover
  98 m2 gross.
- `d = 0.06 m`: 0.00283 m2 each, 141 m2 gross at 50,000.
- `d = 0.10 m`: 0.00785 m2 each, 393 m2 gross at 50,000. Old, grown
  particles at this size must be sparse or they carpet everything.

Against a 65 m2 band area at 12 kt, 50,000 particles at `d = 0.06 m`
give coverage `1 - exp(-141 / 65) = 0.89`. That is the right order for
fresh churn but too much for the whole trail: the target is 85-95%
coverage in fresh foam near the hull, 40-70% mid-trail, 10-30% in the
old lace, with dark pores everywhere except the first boat length of
churn. Consequences:

1. Alive foam at 12-15 kt should be roughly 25,000-40,000, not the full
   60,000 cap. The cap is headroom for slam bursts, turns, and a second
   nearby boat, not a cruising target.
2. Particle size grows with age (fresh 0.02-0.05 m, old 0.04-0.10 m)
   while survival thins count, so gross area stays roughly constant as
   coverage falls. If size grows and count does not thin, the far trail
   becomes a white carpet; check this in the overhead capture first.
3. At 3.5 kt, emission must fall off hard. The band area is under
   10 m2; even 5,000 particles at `d = 0.04 m` (6.3 m2 gross) would
   cover about half of it. Light-air target is a glassy peel with foam
   flecks at the stems: alive foam in the low thousands, driven by
   Froude-scaled rate, not a fixed rate with a speed multiplier that
   saturates.
4. Rate law must not saturate at 12 kt (critique item 6). Rate, sheet
   launch speed, and particle size keep growing from 12 to 15 kt, then
   bow sources shut off as hulls lift. Verify the 12 vs 15 kt pair
   side by side; if 15 kt looks smaller than 12 kt, the law is wrong.

### 3.4 Memory

- Foam struct at 32 B (position, age/life, seed, size): 60,000 x 32 B
  = 1.83 MiB.
- Splash struct at 48 B (position, velocity, age/life, seed, size):
  25,000 x 48 B = 1.15 MiB.
- Indirect args and emitter constants: negligible.
- Total under 3 MiB, allocated once. Any per-frame allocation, buffer
  recreation on toggle, or readback is a defect against this budget.

## 4. Performance, overdraw, and LOD

Proposed desktop target from `AGENTS.md` is 1440p at 60 FPS, pending
target hardware. Budgets below are incremental cost of particle mode
over legacy mode, to be measured with the Unity Profiler and Frame
Debugger on Grant's machine. They are gates, not predictions.

| Item | Budget (High tier, 1440p) |
|---|---:|
| Compute (spawn + update, both pools) | <= 0.15 ms GPU |
| Foam draw | <= 0.35 ms GPU |
| Splash draw | <= 0.25 ms GPU |
| Reflection extra (foam only) | <= 0.20 ms GPU |
| Total incremental vs legacy | <= 0.50 ms GPU |
| CPU (uniforms, dispatch, draw submit) | <= 0.05 ms |
| Managed allocation after warmup | 0 B/frame |
| Draw calls added, main view | 2 |
| GPU readbacks | 0 |

Vertex load is not the risk: 70,000 quads is 140,000 triangles and
280,000 vertices, trivial for the target class of GPU. Fragment
overdraw is the risk, and it is worst exactly where the camera spends
its time: close to the bow.

### 4.1 Overdraw math

At 1600x900 with a 60 degree vertical FOV, focal length is about
779 px. Projected diameter is `d * 779 / distance`, disc area
`pi * px^2 / 4`:

| Distance | d = 0.03 m | d = 0.06 m | d = 0.10 m |
|---:|---:|---:|---:|
| 3 m | 7.8 px / 48 px2 | 15.6 px / 191 px2 | 26 px / 530 px2 |
| 5 m | 4.7 px / 17 px2 | 9.4 px / 69 px2 | 15.6 px / 191 px2 |
| 10 m | 2.3 px / 4 px2 | 4.7 px / 17 px2 | 7.8 px / 48 px2 |
| 20 m | 1.2 px / 1 px2 | 2.3 px / 4 px2 | 3.9 px / 12 px2 |
| 40 m | sub-pixel | 1.2 px / 1 px2 | 1.9 px / 3 px2 |

Worked worst case: leeward bow camera at 3 m, 5,000 fresh particles in
frame at `d = 0.06 m` is about 955,000 fragment invocations, roughly
66% of a 1600x900 frame, before the water underneath is shaded. Locally
in the churn band the overlap factor is 3-5x. Controls, all required:

- Alpha-clip discard so covered pixels are opaque and early-z can help
  where the hardware allows; no soft blended foam carpet.
- Screen-size clamp: minimum about 1 px (below that, thin by hash
  instead of drawing sub-pixel quads that shimmer), maximum about
  24 px (near particles fade or shrink rather than filling the screen).
- Near fade inside about 0.8 m so deck-walking through spray does not
  white out the view.
- Distance thinning by stable hash: keep fraction falls with distance
  while diameter grows as `1 / sqrt(keep)` to hold coverage. Past
  about 60 m, foam particles stop and the `WakeMaskView` lace plus
  underlayer carry the far trail. Splash culls past about 35 m; nobody
  can see a 0.02 m droplet at 40 m, but the GPU still pays for it.
- Overdraw view check in the Frame Debugger / scene overdraw mode at
  the leeward bow framing. If the churn band shows sustained 5x+
  overdraw at High tier, cut fresh-foam size before cutting count:
  coverage scales with `d^2`, so size is the strong lever.

### 4.2 LOD tiers

Tier is a quality setting, not a per-frame auto-scaler, until profiling
says otherwise. Size multiplier partially compensates count so coverage
does not collapse; full compensation (`sqrt(cap ratio)`) makes particles
chunky, so lower tiers accept thinner lace and lean harder on the
shader underlayer.

| Tier | Foam cap | Splash cap | Size x | Foam range | Splash range | Reflection |
|---|---:|---:|---:|---:|---:|---|
| Ultra | 60,000 | 25,000 | 1.00 | 70 m | 40 m | Foam + splash |
| High | 45,000 | 18,000 | 1.10 | 60 m | 35 m | Foam only |
| Medium | 28,000 | 12,000 | 1.25 | 45 m | 28 m | Foam, thinned 50% |
| Low | 14,000 | 6,000 | 1.60 | 32 m | 20 m | Off |
| Off | 0 | 0 | n/a | n/a | n/a | Legacy mode |

Multi-boat rule: the cap is a *scene* budget, not a per-boat budget.
Eight AI boats at 70,000 each is 560,000 particles and is not happening.
Player boat gets its full tier share; AI boats split a shared pool by
distance (nearest AI gets the most), and distant AI wakes are shader
lace only. Decide the split before wiring AI emitters, not after a
fleet race tanks the frame rate.

Platform rule: compute shaders are unavailable on some targets (notably
WebGL). Those builds fall back to legacy mode automatically. The toggle
must report the fallback instead of silently showing legacy while
claiming particle mode.

## 5. A/B toggle: legacy vs hybrid

One switch, two looks. Mode B is the hybrid of section 2.4; there is no
separate diagnostic hybrid mode, because the hybrid is the candidate
shipping look. A pure-particle mode does not exist: if captures suggest
the residual is helping or double-drawing, that is judged by changing
the residual fractions, not by flipping to a third mode.

- **Mode A (legacy):** `_WakeParticleMode = 0`, sheet gain 1, legacy
  spray gains 1, particle pools not dispatched and not drawn. Hidden
  pools must cost zero: no dispatch, no upload, no draw. (Critique
  item 8 is the cautionary tale.)
- **Mode B (hybrid particles):** foam and/or splash pools on, wake white
  foam at a 15% residual plus Voronoi filler and a dark trough lane,
  sheet ribbon at 0.25, whisker spray at 0.15, event bursts at 0.5,
  contact collar and cyan aeration unchanged, far lace unchanged.
  Foam and splash gate independently on pool support, so a build with
  only one pool working runs a half-hybrid; session notes must record
  which pools were actually supported (the host logs a warning per
  unsupported pool at startup).
- **Control surface as implemented:** Shift+F4 in Play toggles
  `WakeParticleView.Enabled` (plain F4 is the graphics tuning panel),
  default off, logged as `[FoilLab] Wake particles: True/False`. There
  is no settings entry and no environment variable. Headless captures
  therefore cannot select mode B at all today (section 6.1); adding an
  environment variable for ShotTool is the unblock, and its name should
  be recorded here when it lands.
- **Gates beyond the toggle:** particle mode also requires the wave wake
  on, the HDRP ocean inactive, and the camera above water. Any of those
  flipping off returns the legacy gains the same frame and requests a
  pool clear, so re-enabling never pops stale foam back in. Disabling
  `EnvironmentView` likewise resets every mode-coupled gain.
- Default stays A until Grant approves B from matched captures. Flipping
  the toggle must not reallocate buffers, reload the scene, or reset
  boat state; pools clear on the way back on and the wake rebuilds over
  one foam life (life range 3.5-10 s, so allow at least 10 s) after a
  flip, and captures taken inside that window are invalid. Field spawn
  covers the arm astern immediately, but coverage and age mix are not
  mature until the rebuild completes.
- Same seed, same sun, same profile, same speed, same camera for both
  sides of a pair. If any of those differ, the pair proves nothing.

## 6. Capture plan: Hobie 16 at 3.5 / 8 / 12 / 15 kt

The 12-15 kt requirement is captured at both endpoints. Four speeds,
four views, two modes: 32 stills for the core matrix, plus a sunset
reflection subset. Mode B here means the hybrid of section 5, so every
B frame is also evidence about the residual fractions and the Voronoi
web, not just about the particles. Record boat speed from telemetry/HUD
in every capture note; "about 12" is not a speed. As of this update the
matrix is manual Play-mode work: AgentShots cannot select mode B, cannot
set boat speed, and captures the wrong boat (section 6.1).

Views:

1. **Overhead:** high, looking down at boat and full trail. Judges V
   angle, dark centre and trough lane, band coverage, far-trail
   thinning, carpeting, and whether the Voronoi web reads as foam lace
   or as a honeycomb/double web (section 2.6).
2. **Chase:** astern, low, wake in foreground. Judges stern wash,
   rooster tail, transverse lace, trail end behaviour, and
   double-brightening where the 15% residual meets particle foam in
   the 10-30 m band.
3. **Leeward bow:** low, close, lee side stem. Judges sheet droplets
   over the 0.25-gain ribbon, contact line, churn coverage, foam
   sticking over crest and trough, overdraw framing. Record tack; lee
   side flips with tack, so the bearing sign must flip too.
4. **Reflection:** low grazing angle, stern quarter, sun low. Judges
   foam present and aligned in the planar reflection, splash absent
   from the mirror, albedo blowout, and strand/pore contrast at
   grazing angles.

At each speed, hold speed steady for at least 10 s (the full foam life
range) before capturing, on a straight course, then capture all four
views without changing wind or trim. Note the sea regime in the session
notes: FFT sticking (section 2.5) is only exercised when an FFT ocean
is drawn, and a calm legacy/Gerstner session proves nothing about it.
Where the venue allows, repeat the 12 kt overhead and leeward bow pair
in an FFT-drawn sea state. Add three motion checks per speed where
practical: a turn (stern wash sheds along the old path), a slam or
crest crossing (single crown burst, not triple), and at 15 kt a
hull-flying moment if achievable (bow sources shut off, no displacement
V). Stills prove coverage; only motion proves flicker, popping, and
swimming. Capture short clips for the 12 kt leeward bow and overhead
views in both modes if the tooling allows.

File naming: `wake_<mode>_<speed>kt_<view>_<sun>.png`, for example
`wake_B_12kt_leeward-bow_sun25.png`. One folder per session, never
overwrite a previous session's captures.

### 6.1 AgentShots: legacy-only, wrong boat, no speed control

Inspected `Tools/AgentShots.ps1` and `ShotTool.cs` (the latter from git;
it is outside this checkout's sparse cone). AgentShots is a thin headless
launcher around `FoilLab.EditorTools.ShotTool.Begin`:

- Parameters: `-Out` (default `Shots/phase3/run`), `-Sun` (integer,
  default 25), `-Views` (semicolon list of
  `dist,height,bearing,aimForward,aimHeight`; bearing 0 at bow,
  +90 starboard).
- Hardcoded environment: `FOILLAB_SHOT_LAKE=cda`,
  `FOILLAB_SHOT_BOAT=hobie`, `FOILLAB_SHOT_TIMES=10`,
  `FOILLAB_SHOT_SIZE=1600x900`, `FOILLAB_SHOT_PROFILE=1`.
  `FOILLAB_SHOT_LAKE` is required; without it the world stays deferred
  for the menu and every frame is empty sky.
- Unity path is hardcoded to
  `C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe`,
  batchmode, log written to `unity.log` in the output folder. Needs
  the GPU and no other editor open on the project.
- It lists the PNGs it produced. It does not check them. Opening every
  frame and reading `unity.log` for shader errors is on the operator.

ShotTool semantics verified from source, so these are no longer open
questions: `FOILLAB_SHOT_TIMES` is seconds of play at which timed shots
fire (AgentShots' `10` is one shot at 10 s, then the bowcam views);
`FOILLAB_SHOT_PROFILE=1` installs `MapEnvironmentController` so the map
profile applies headless; `FOILLAB_SHOT_BOWCAM` entries are
`dist,height,bearing[,aimForward[,aimHeight]]` with aimHeight defaulting
to 0.3 m, and each bowcam run logs boat class, speed in kt, roll, and
per-hull wet/immersion/speed to `unity.log`; `FOILLAB_SHOT_TWS` sets
true wind in kt; `FOILLAB_SHOT_BOAT` takes a boat class id such as
`hobie16`.

Limits that matter for this QA:

- **No mode B.** Nothing in ShotTool or AgentShots sets
  `WakeParticleView.Enabled`, and there is no environment variable for
  it. Every AgentShots frame is mode A. Scripted A/B waits on a wake-mode
  environment variable (section 5); until then, do not present an
  AgentShots run as particle evidence.
- **Wrong boat.** AgentShots hardcodes `FOILLAB_SHOT_BOAT=hobie`, which
  is the Hobie 14 class id; the Hobie 16 is `hobie16`. The script
  overwrites the variable, so it cannot be corrected from the caller's
  environment. AgentShots frames are Hobie 14 legacy frames.
- **No boat-speed control.** `FOILLAB_SHOT_TWS` sets wind, not speed,
  and AgentShots does not set it. The 3.5 / 8 / 12 / 15 kt matrix
  cannot be produced headless today; the bowcam log line at least
  records the speed actually achieved. Do not label a capture with a
  speed the tool did not set.
- **Fixed size and profile.** 1600x900 and profile 1 only. Fine for a
  legacy smoke check, not a substitute for a 1440p perf run or a
  daylight check at other profiles.

What AgentShots is still good for: a mode A smoke run proving the
project compiles, the water renders, and the legacy wake is unchanged,
with the log checked for shader errors and pool-support warnings.
Starting view strings for that smoke run, and for the manual matrix
once a wake-mode variable exists, to be verified against the first
test frames and corrected in this file once framing is known. Bearing
+90 is starboard; use -90 for the leeward bow on the opposite tack.
Aim is metres forward of the boat centre, so negative aim centres the
trail astern.

```powershell
# Overhead, chase, leeward bow (starboard tack example), reflection.
# Mode A, Hobie 14 only: a smoke check, not the capture matrix.
$views = "18,32,180,-12,0;16,5,180,-6,1;6,1.2,90,2,0.5;12,0.7,135,-2,1"
./Tools/AgentShots.ps1 -Out Shots/wake-particles/smoke-a -Sun 25 -Views $views
```

Use a new output folder per run. Compare A and B only within the same
sun, views string, and session conditions, which today means the manual
session below.

### 6.2 Manual capture (the speed matrix, until ShotTool grows controls)

1. Open the HDRP project, playable scene `Assets/FoilLab/Scenes/FoilLab.unity`.
   Confirm no second editor instance is open on the project. Confirm
   `Assets/FoilLab/Resources/FoilLabShaderRefs.asset` lists
   `WakeFoamPoint` (guid `8a4a1f33b201479ab1713fd850f2c307`) and
   `BowSplashPoint` (guid `9e8898f2c2684c7788fba1c3f7713619`). Check the
   console for the per-pool unsupported warnings; a session with only
   one pool supported is a half-hybrid and must be labelled that way.
   The `_SeaStickOn` host binding is wired in code (section 2.5); what
   the session must record is the sea regime, because FFT sticking is
   only exercised when an FFT ocean is drawn.
2. Select Hobie 16 (class id `hobie16`, not `hobie`). Note venue,
   profile, wind, sun angle, sea regime, and quality tier in the
   session notes. Daylight first (sun near 25 degrees), sunset subset
   after (near 7 degrees).
3. Mode A is the default. Sail or drive the boat to 3.5 kt, hold steady
   10 s, capture overhead, chase, leeward bow, reflection. Repeat at 8,
   12, and 15 kt. Note actual speed and tack per capture.
4. Press Shift+F4 for mode B without changing anything else, and confirm
   `[FoilLab] Wake particles: True` in the console. Wait at least 10 s
   at speed for the hybrid wake to mature. Repeat the four speeds and
   four views. Judge the hybrid specifically: trough lane dark, no
   double-bright band where the 15% residual meets particles, sheet
   ribbon reading as film under droplets rather than a second sheet,
   Voronoi web reading as lace rather than honeycomb or double web.
5. Motion checks in mode B at 12 kt: turn, slam/crest, and a run up to
   15 kt watching bow sources as the hull lifts. Watch for web crawling
   or moire as the camera moves, strand patterns swimming through the
   water, and foam floating or sinking through crests. Short clips if
   possible; otherwise note behaviour in writing with timestamps.
6. Perf pass in the same session: Profiler GPU timings for compute
   (including the Voronoi search and the per-frame sea binding), foam
   draw, splash draw, and the water filler cost at 1440p in the
   leeward bow and chase framings, modes A and B, plus GC allocation
   check over 60 s.
7. File the session as one folder with notes: build/branch, tier,
   profile, wind, sea regime, speeds achieved, tack, pools supported,
   and any capture that could not be taken and why.

## 7. Unity verification steps

In order. Do not skip to captures with a dirty console.

1. **Compile:** open the project, confirm zero console errors and zero
   shader errors. Check `unity.log` from any batchmode run, not just
   the editor console. Historically an undefined `FL_Collar` in
   `WaterRealistic.shader` blocked the water shader; confirm current
   state rather than assuming either way. Confirm
   `FoilLabShaderRefs.asset` still lists the `WakeFoamPoint` and
   `BowSplashPoint` guids in section 6.2 after
   `FoilLabBuild.RefreshShaderRefs` runs; without them a player build
   can strip both shaders while the editor looks fine, and mode B
   draws nothing in the player.
2. **Tests:** run the EditMode suite (and PlayMode where camera or
   rendering behaviour is touched) with a filter relevant to wake/water,
   and compare failures against a pre-change baseline before attributing
   them. Record pass/fail counts.
3. **Mode A regression:** legacy wake looks and costs what it did before
   the change. Particle buffers may be allocated but must not dispatch,
   upload, or draw.
4. **Mode B smoke:** Shift+F4 on, console logs the toggle, pools spawn
   at both hulls, foam sticks to the surface over waves (no floating,
   no sinking through troughs) in both an FFT-drawn and a Gerstner sea
   state, splash arcs and dies near the surface, trail thins into
   Voronoi lace, trough lane and centre stay dark, residual foam does
   not double-brighten against the particles.
5. **Toggle:** flip A/B/A at speed. No hitch beyond one frame, no
   buffer reallocation, no leaked `GraphicsBuffer`s after scene reload
   or repeated flips, wake rebuilds over about 5 s.
6. **Speed law:** 3.5 kt glassy peel with flecks, not carpet; 8 kt
   defined bands; 12 kt full churn; 15 kt bigger than 12 kt; hull
   flying shuts bow sources off. Any saturation or shrink between 12
   and 15 kt fails the check.
7. **Events:** single slam gives a single crown; turn sheds stern wash
   along the old path; pause and time scale freeze/slow particles with
   the sim, no catch-up burst on resume.
8. **Reflection and refraction:** foam present and aligned in planar
   reflection (layer 0, optics updated after the pools), splash absent
   from the mirror (no-reflect layer), no double-bright foam, no foam
   in refraction/depth buffers, sunset grazing angle does not blow out.
9. **Perf:** budgets in section 4 at 1440p, leeward bow and chase
   framings, High tier, modes A and B. Frame Debugger confirms 2 added
   draws in main view, expected reflection draws, no surprise passes.
   Profiler confirms 0 B/frame allocation after warmup.
10. **LOD:** each tier renders, coverage degrades gracefully, distance
    thinning does not flicker or swim, the disc web and water filler
    low-pass into their mean instead of moire, far trail hands over to
    shader lace (filler fades 140-260 m) without a visible seam or
    double foam.
11. **Multi-boat:** AI boats present, scene cap respected, distant AI
    wakes fall back to lace, frame cost stays inside budget.
12. **Fallback:** platform without compute (or forced off) shows legacy
    mode and reports it as legacy.
13. **Captures:** core matrix and sunset subset per section 6, matched
    A/B pairs, full-resolution links for Grant, comparison slider where
    practical. Label editor timings as estimates; player performance is
    measured separately.

Acceptance is Grant confirming B is an improvement over A from the
matched captures. Until then: default stays A, nothing merges to
`hdrp-migration`, and particle mode is described as unproven.

## 8. Blockers and open questions

Closed since the first draft of this document, in code only, none of it
verified in Unity: the FFT/Gerstner host binding is wired
(section 2.5); the toggle is bound to Shift+F4 with legacy default
(section 5); mode B is defined as the hybrid, with per-pool gating
(section 2.4); the Voronoi spiderweb exists at all three scales
(section 2.6); `hobie` is resolved as the Hobie 14 class id and
`hobie16` as the Hobie 16; ShotTool's environment surface is inspected
(section 6.1). What remains:

1. **No Unity or GPU on the agent VM.** All visual and perf verification
   needs Grant's machine. This document cannot close that gap; it can
   only make the session on his machine count.
2. **No scripted mode B.** There is no environment variable or settings
   entry for wake mode, so AgentShots and ShotTool captures are always
   legacy, and AgentShots additionally hardcodes the Hobie 14 and cannot
   set boat speed. The 3.5 / 8 / 12 / 15 kt A/B matrix is manual until
   ShotTool gains a wake-mode variable (and AgentShots a boat
   override). This is the main blocker for repeatable matched pairs.
3. **Hybrid fractions are untuned guesses.** 15% residual wake foam,
   0.25 sheet gain, 0.15 whisker, 0.5 event bursts, and the trough-lane
   suppression were chosen in code, not from captures. If the overlap
   band double-brightens or the residual reads as a second wake, these
   numbers move before any particle tuning does.
4. **Voronoi triple web unproven.** Placement network, disc interiors,
   and water filler are three different networks; alignment, honeycomb
   regularity, moire, and crawling are all open until the overhead and
   leeward bow captures exist. Their GPU costs (compute search, disc
   fragment search, water filler to 260 m) are likewise unmeasured.
5. **G0 baseline profile still owed.** Incremental budgets in section 4
   are relative to legacy mode; without a baseline capture of legacy
   cost on Grant's machine, "incremental" cannot be proven, only
   estimated. The per-frame sea binding (array copies plus
   `FftOceanUpload.Apply` on two kernels) is part of that incremental
   cost and has no measured number.
6. **FFT sticking edge cases.** Binding is wired, but the FFT-drawn
   with null upload path falls back to flat plus wake by design, bow
   ridge and local hull height are not in the sticking height, and
   splash kill is a mean-sea-level band, not the local wave face. Foam
   inside the hull span and droplets on steep faces can sit off the
   drawn surface; captures decide whether it reads.
7. **Reflection pass behaviour.** Foam is on layer 0 and the optics
   update now runs after the pools, splash is excluded by layer. That
   the mirror shows foam aligned, at acceptable cost, is unverified.
   Reflection captures in the matrix exist to answer this.
8. **Local checkout state.** Grant's local tree has historically carried
   uncommitted work and stash conflicts in water shaders. Whoever runs
   the capture session must confirm what is actually in the build being
   captured, and must not drop any stash or conflict copy to get there.
9. **Multi-boat split undecided.** Scene cap is specified; the
   distance-based split among AI boats is not. Needed before fleet
   racing uses particle wakes.
10. **WebGL fallback untested.** Compute-less fallback to legacy is
    specified, not verified. The website build must not regress when
    this lands.
11. **Shader stripping: closed in repo, unproven in player.**
    `WakeFoamPoint` and `BowSplashPoint` guids are now appended to
    `FoilLabShaderRefs.asset` (37 to 39 entries), so `Shader.Find`
    should resolve both in a player build. Confirm on Grant's machine
    that `RefreshShaderRefs` keeps both entries and that a player
    build actually draws mode B; editor-only success proves neither.
