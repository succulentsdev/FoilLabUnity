# Splat format notes (UnityGaussianSplatting reference)

Reference for plan section 9 (D) and 6.3 (interchange sample). Source: public pages of
https://github.com/aras-p/UnityGaussianSplatting read 2026-12-14 (README, `docs/render-pipeline-integration.md`,
`package/Runtime/*.cs` raw files). No clone, no install. Revision not pinned: record the commit before any real test.

Evidence tags: **[src]** read in upstream source/README via page fetch (the fetch tool summarised pages, so exact
expressions were quoted by a small model, not diffed; re-read the pinned commit before relying on a digit);
**[std]** standard original-3DGS/Inria convention from memory, not read from upstream; **[ours]** verified by our own
numpy reference in `Tools/VenueCapture/splat_calibration.py` (tests pass); **[gap]** unknown or not stated.

## 1. PLY attribute layout
- Binary little-endian PLY only; one `vertex` element; every splat property must be `float` [src]. Header parser also tolerates
  `double`/`uchar` scalars structurally, duplicate names rejected, file must hold `count*stride` bytes [src].
- Required names (lookup is by name, file order irrelevant): `x y z scale_0 scale_1 scale_2 rot_0 rot_1 rot_2 rot_3 f_dc_0 f_dc_1 f_dc_2 opacity` [src].
- `f_rest_*` count must be 0, 9, 24 or 45 (SH degree 0..3) [src]. `nx ny nz` are not required [src, inferred from the required list].
- Inria export order is `x y z nx ny nz f_dc_0..2 f_rest_0..44 opacity scale_0..2 rot_0..3` [std]; our generator writes exactly this [ours].
- Comment lines in the header: **[gap]** upstream's header parser behaviour on `comment` lines was not seen; our PLY omits them by default (`--ply-comment` opt-in).
- Optional `<basename>.json` beside the PLY = original-paper `cameras.json` (position + 3x3 rotation) [src].
- Limits: 1..16,000,000 splats per file (`GaussianSplatData` constructor) [src]; non-finite/degenerate splats raise "Invalid or unrepresentable values at splat N" [src].
- Also reads SPZ v1-4 (Scaniverse); irrelevant to our pipeline.

## 2. Activations
| attribute | stored | used | tag |
|---|---|---|---|
| scale | log | `exp(scale_i)` (std dev, metres in splat space) | src |
| opacity | logit | `sigmoid(v) = 1/(1+exp(-v))` | src |
| colour | `f_dc` | `rgb = f_dc*0.2820948 + 0.5` (SH C0) | src |
| rotation | quaternion | normalised in `PrepareDataJob` before smallest-three packing (zero-length rejected, `lengthsq < 1e-20`) | src |

## 3. Quaternion order
PLY `rot_0..rot_3` are **w,x,y,z** in the Inria file [std]. Upstream reads the four properties as `float4(rot_1, rot_2, rot_3, rot_0)`, i.e. XYZW internally, which is the same quaternion re-ordered [src]. Misreading `rot_0` as x produces a visibly wrong L-cluster in our renders (`quat_order="xyzw"` switch, tested) [ours].

## 4. SH layout and colour space
- `f_rest` is **channel-major**: coefficient c of R at `f_rest[c]`, G at `f_rest[c+K]`, B at `f_rest[c+2K]`, K = 3/8/15 non-DC coefficients per channel [src; matches our writer, tested].
- Colour is evaluated as a linear-in-SH value with a +0.5 DC offset, clamped at 0 [std]. No sRGB/linear conversion is documented in what was read; the splat framebuffer is `R16G16B16A16_SFloat` and splats are composited into the camera colour buffer [src], so treat values as display-referred like the training images. **[gap]** whether upstream applies any gamma/linearisation in the composite shader (shader not read).
- Basis sign convention: Inria `eval_sh` (deg1: `-C1*y*sh1 + C1*z*sh2 - C1*x*sh3`), view direction = splat position - camera position [std]. Our reference implements this; upstream's shader was not read. The calibration SH marker (red from +X, cyan from -X) is how to confirm it.
- Packing on GPU: DC colour as biased RGB10E2 (range -0.3125..3.68), SH as 16-bit (5-6-5) per coefficient with a per-splat fp16 range [src]. This is lossy: small asymmetric SH terms can be quantised; test on glass-like assets.

## 5. Axis conventions (important)
- Upstream's PLY path applies **no axis flip and no handedness conversion**; positions are used as stored, the object transform enters as `localToWorld`, with no negative-scale handling [src].
- Camera JSON import negates the Y and Z basis columns (`up = -col1`, `forward = -col2`), x unchanged [src]. That is the OpenCV-to-Unity-style camera fix; the extra forward negation means the example scenes presumably rely on a rotated splat GameObject. **[gap]** exact example rotation not read; do not assume.
- Unity is left-handed, 3DGS/COLMAP right-handed. A rotation-only transform cannot fix handedness. Options: negative-scale transform on the splat object (**[gap]** unverified whether upstream's covariance/sort/SH path survives it), or bake the reflection into the data. The latter is implemented and proven in `splat_calibration.mirror_x`: x -> -x, quaternion (w,x,y,z) -> (w,x,-y,-z), scales unchanged, negate SH coefficients of x-odd basis indices {3,4,7,10,13,15}. Positions-only flip is demonstrably wrong; the full recipe equals a mirrored view to 1e-6 at SH degree 3 [ours]. This is the "convert exactly once" rule of plan 6.2.
- Our calibration asset frame: right-handed, Z up; cameras OpenCV (x right, y down, z forward), `x_c = R X + t` [ours].

## 6. How loading works (differs from older versions)
The current upstream has **no editor importer / baked asset**. `GaussianSplatRenderer` takes a PLY/SPZ path (relative to StreamingAssets, relative to cwd, absolute, or URL), reads it in 64 MiB async chunks, converts in Burst jobs, then uploads to GPU buffers; source buffers are freed after conversion [src]. Consequences:
- The PLY is the shipping artifact, and upstream's convenient location is `Assets/StreamingAssets`. Plan 9 says keep source PLYs out of shipping StreamingAssets. Use an absolute/external path in the isolated test project, or a deliberate converted build-only file. Generated calibration PLYs here stay under `Tools/` or scratch, never `Assets/`/`StreamingAssets/` (the script refuses).
- Older upstream versions (and many guides) describe an Asset Creator with Very High/High/Medium/Low/Very Low presets, chunked/quantised assets and an Editor "Create Asset" step **[std, from memory; not present in the current README]**. Pin a revision and do not mix docs between versions.

## 7. Memory per mode (README figures [src], cross-checked against `GetSHDataSize`)
Per splat, resident CPU/upload data: positions 12 B (float32 x3) + rotation 4 B (smallest-3, 10-bit) + scale x3 and opacity as half 8 B + colour 4 B = **28 B**; SH adds `((2 + 2K + 3)/4)*4` B -> **36 / 48 / 60 B** at degree 1/2/3 (checked by hand: 8, 20, 32 B). GPU render buffers: **44 B/splat Sorted Blended** (view data 28 B + sort), **28 B/splat Stochastic** (no sort buffers) [src].

| splats | deg 0 | deg 1 | deg 3 | + render buffers (sorted) |
|---|---|---|---|---|
| 0.5 M | 14 MB | 18 MB | 30 MB | +22 MB |
| 2 M | 56 MB | 72 MB | 120 MB | +88 MB |
| 6.1 M | 171 MB | 220 MB | 366 MB | +268 MB |

Estimates only (arithmetic on README bytes; excludes the full-resolution `R16G16B16A16` splat target, per-camera extras, fallback textures; plan 9 item 5 requires measuring). README benchmark: 6.1 M splats 1200x797 on an RTX 3080 Ti 6.3 ms total [src]; not a claim for this project.

## 8. HDRP requirements
- Unity 6 or later for URP/HDRP; example project `projects/GaussianExample-HDRP` (Unity 6000.0, claimed fine in later 6000.x) [src].
- **Windows must use DX12 or Vulkan; DX11 does not work** [src]. MSAA unsupported [src].
- Setup: Custom Pass Volume with a `GaussianSplatHDRPPass`; inject either before transparencies or after post-processing. After post usually looks better; before-transparents conflicts with auto-exposure [src].
- Pass behaviour: splats drawn after opaques/sky, depth-tested against camera depth, composited from a float RT into `cameraColorBuffer`; unlit (no lights, shadows, probes, fog/sky interaction); semi-transparent objects do not blend correctly with splats [src]. The pass has no camera-type or exposure logic and the author notes uncertainty about proper custom-pass usage [src].
- Renderer skips preview cameras; reflection cameras not filtered [src]. So the mirror/refraction camera for our planar water will also receive splats unless excluded (plan 9 D2/D3 already demands this).
- Unmaintained: README says no significant further development planned [src]. Treat as a pinned reference, expect to own the fork.

## 9. Plan gaps found
1. **No importer/asset step upstream**: plan 9 talks about "import size" and an imported scene; reality is runtime PLY/SPZ loading. Decide the shipped format (own converted/quantised container vs raw PLY) before D size comparisons; the StreamingAssets exclusion needs an explicit external path.
2. **Handedness is not handled upstream** (section 5). Plan 6.2 assumes a one-time conversion; the recipe exists now (`mirror_x`) but a general GeoFrame-basis version (arbitrary rotation + reflection, SH rotation for degree >=1 when the basis rotates) is not written. Rotation-only alignment of an object needs no SH change only if the *object transform* does it; baking it into the data needs SH rotation (Wigner) [std]. Prefer, per plan 6.2, to keep the PLY in reconstruction space and transform at render/bake.
3. **Exposure**: HDRP pass is exposure-unaware and "after post-processing" splats skip the grade/exposure the scene gets; plan D asks for exposure and golden-hour/night tests; trained colours are display-referred, so day/night will not follow.
4. **Reflection pass**: not filtered upstream (section 8); the plan's mirror-only-inclusion concern is real, needs a per-camera gate.
5. **TAA/depth**: splats do not write depth (Sorted Blended) so DLSS/TAA/motion vectors and contact-shadow/fog depth see through them; plan 9 D1 lists TAA but not this root cause.
6. **16 M splat file cap, 28-60 B/splat**: plan has no splat-count budget table; add one per sector (see section 7).
7. **Comment lines in PLY header** unknown (section 1); SH quantisation (section 4) is lossy for the glass tests in 6.3.

## 10. Calibration asset
`python Tools/VenueCapture/splat_calibration.py generate --out <scratch dir>` writes `SYNTHETIC_calibration.ply` (Inria degree-1, ~110 splats, ~8 KB), reference PNGs from six known cameras and `SYNTHETIC_calibration.json` (camera extrinsics, landmark world points and their expected pixel positions). Contents: X/Y/Z arrows of different lengths (3/2/1.2) with round tips, an L-shaped anisotropic cluster rotated 30 degrees, a right-handed helix, an opacity ramp (0.05..0.95), a scale ramp (0.05..0.20), and a view-dependent marker (red from +X, cyan from -X). In any candidate renderer check: X arrow right of Z from the -Y camera, arrow lengths, L orientation, helix chirality, ramp order, marker colour flip. All outputs are SYNTHETIC (filenames, sidecar, PNG text chunk).
