# Boat realism upgrade: status

Queue: 1 International Moth (in review) -> 2 18ft Skiff (blocked on Moth approval) -> rest of fleet.

## 1. International Moth: awaiting Grant's approval (2026-12-17)

**Files**
- Master: `ArtSource/blend/international-moth/InternationalMoth_master.blend`, rebuilt by `upgrade_detail.py` (idempotent, run in place on the master).
- Backups: `InternationalMoth_master.pre-upgrade-20261217.blend` and `backup/model.pre-upgrade-20261217.glb`.
- Specs: `dimensions.json`, with a source and status for every value.
- Renders: `ArtSource/captures/international-moth/upgrade/`: `baseline_hdri/` (before) and `v5/` (after). `v5/compare_*.png` puts them side by side; the audits are `baseline/AUDIT.md` and `v5/AUDIT.md`.
- GLB: `Assets/StreamingAssets/boats/international-moth/model.glb`.
  - 79,042 tris (was 17,556); 2.06 MB with Draco (was 4.42 MB uncompressed).
  - All 47 old nodes keep their names and transforms; 36 `UPG_*` detail nodes were added.

**Dimensions** (model / target)

| Item | Model | Target |
|---|---|---|
| LOA | 3.355 | 3.355 (class max) |
| Overall beam | 2.241 | ≤ 2.250 (class max); was 2.318, illegal |
| Mast | 6.243 | ≤ 6.250 |
| Sail area | 8.18 m² | ≤ 8.25 |
| Luff | 5.14 m | 5.185 rule limit (reference point unconfirmed) |
| Main foil | 0.95 span, 0.133 root chord, 12% t/c | 0.95, 0.12, 12% (estimates) |
| Rudder foil | 0.70 span, 12% t/c | 0.70, 12% (estimates) |
| Stations from bow | mast 0.96, main foil 1.48, rudder stock 0.35 aft of transom | unchanged NOTES.md rulings |

**What changed**
- Hull shape untouched: the pivot and origin assertion passes within 1 mm.
- Foils: cambered, tapered, elliptic tips, with hinged flaps and a bulb fairing.
- Racks and tramps: 24-sided tapered tubes with fittings; tramps have sag, binding and lacing; hiking straps are padded.
- Deck and wand: non-skid pads, coaming and blocks on deck; the wand has a pushrod and bellcrank.
- Gantry and tiller: the gantry lands on bolt pads; the tiller has a universal joint and an extension with a grip.
- Rig and sail: tapered oval mast, vang and control lines; roached, battened sail with a window.
- Materials:
  - Carbon twill weave on spars and racks.
  - Glossy clearcoat on the hull gelcoat and foils (albedo 0.80, no clipping).
  - Brushed stainless hardware.
- Material renames, which Unity classifies by name: `Mat_Foil_Carbon` → `Mat_Foil_Composite` (shades as foil, not carbon), `Mat_Metal` → `Mat_Stainless`.

**Verification**
- Offline `check-cs` FoilLab.Runtime: PASS, 0 errors. This needed `-ExtraFiles` for `CdaWaterfront.cs`, an uncommitted file from other work.
- GLB round trip: PASS (nodes, pivots within 0.5 mm, +Y up, no rig meshes).
- Not done: Play-mode check and in-game shots. The Unity editor was open, and `ShotTool` batchmode needs it closed.

**Round 3 (2026-12-18): rig in the GLB, tramp fix**
- The Moth has no class bake, so in game it used to show no mast and a flat debug triangle for a sail.
- The GLB now carries the rig:
  - Under `Pivot_Mast`: GlbMast, hounds, tangs, head, base sleeve.
  - Under `Pivot_Boom`: GlbBoom, hardware, control lines, vang blocks, `GlbMainsail` and the GlbSail* parts.
- Sail: 8.18 m², 1.8 mm thick, UVs by chord and height, camber modelled to starboard.
- GLB: 98,322 tris, 2,067,844 B. The 47 old nodes are unchanged and `Pivot_Boom` has identity rotation.
- `GlbHardwareDriver` yaws `Pivot_Boom` by `Out.MainAngle` and mirrors the `GlbMainsail`/`GlbSail*` nodes in local z so the camber sits to leeward. `BoatDebugView` drops its stand-in sail when the GLB draws one.
- Tramp: plain-weave grey (~0.165 base, ~3 mm cells, roughness 0.85, no clearcoat).
- Renders: `ArtSource/captures/international-moth/upgrade/v6/`.
- Backups: `*.pre-rig-20261218.*`.
- Offline check-cs: PASS. This needed `-ExtraFiles` for the uncommitted `CdaWaterfront.cs` and `SanDiegoAssets.cs`.
- Mast top 6.609 m vs the sim's MastTopY 6.66 (−5 cm).

**Open / polish**
- In-game check: Draco load, pivots, how BoatLit shades the new materials, boom swing and camber flip.
- No under-wing diagonal struts, because photo 8 shows none. Grant to confirm.
- Sail: throat-point definition (IMCA measurement manual) unconfirmed. Head chord 0.49 m; colour charcoal; no orange panel stripes.
- Flap chord is 24% of total chord, set by the fixed hinge pivots. Wand and flap linkage stay static until Unity has drivers for them.
- Hull beam (0.35) and foil spans are estimates; no public lines or foil data.
- No foredeck fairing or carved cockpit recess, because the hull shape is signed off.
- Not committed.
