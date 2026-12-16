# Ocean overhaul (branch `ocean-overhaul`, 2026-12-15)

Reference: Noniv/web-ocean (JONSWAP + Donelan-Banner spreading, LEAN slope moments, Jacobian foam with exp decay, gusts on short cascades only).

## Audit: root causes
1. **Wind broke wave scaling.** One wind scalar drove height (growth law, Hs ∝ U²), horizontal chop (Choppiness 1.2 to the MaxKH cap) and every shader ripple layer (`windK`, `capK`, `windW`, `distAlpha` all ramped on `uWindSpeed`). Big seas meant louder micro-noise. `uDetailAmp`, `uNoiseAmp`, `uNoiseVar`, `uBaseVar` and `uWhitecap` are set by the driver but WaterRealistic never reads them (dead).
2. **1D rows.** Wind-sea slots near the spectral peak kept only 0.35 of the band spread: ±6–16° for the energy-carrying waves (FFT: s ≈ 26 at the peak). The Ocean swell sits only 25° off the wind, and the Lake has no second train.
3. **Whitecaps were invisible.** The mask was `1 − J ≥ 0.38` (absolute), but the sea's rms of `1 − J` is 0.08–0.16 (Σk·ha ≤ MaxKH 0.8), so 0.38 is 3–4.5σ. The breakup mask (`smoothstep(0.5, 0.68)`) then hid most of what remained. The persistent foam buffer ran only for `Regime == Ocean`.

## Changes
- **Sim** (`SeaState`, `SeaField`, `OceanSpectrum`, `SpectralOcean`, `WaveModel`):
  - `PeakSpreadFrac` (regimes 0.6) widens the peak-band spread.
  - `WindSeaScale` sets chop height independently of swell.
  - `WithSwell(hs, λ, angle)` adds a swell to any regime.
  - `WaveModel.WindOverrideMs` lets the sea build from a preset wind while the boat sails the true wind.
  - `FoldRms` is the rms of `1 − J`.
  - CPU and GPU still evaluate one surface; parity tests pass at 2 cm.
- **Whitecaps:** the threshold is now in σ of `FoldRms` (`uFoldRms`, `_WVCapThr`), with `_WVCapCoverage`. The persistent crest foam (`FftOceanUpload`) now runs in every regime with the same σ threshold and a tunable decay. Trailing foam streaks downwind (`_WVStreakLen`). Foam is lit by sun plus sky ambient. `_WVCapDebug` shows 1 = raw σ heatmap, 2 = final mask.
- **Shader detail:**
  - `_WVWindCouple` decouples ripples from wind.
  - Gust lanes (`_WVPawStrength`) now work at any wind.
  - Kaplanyan-style specular AA from `ddx`/`ddy` slope variance (`_WVSpecAA`), plus a distance roughness floor (`_WVRoughFloor`).
  - `_WVTurbidity`.
  - Thin-crest backlit SSS lobe.
- **Presets:**
  - `WaterPreset.cs` holds `WaterLook` with Calm, Medium and Stormy, plus a `WaterPreset` ScriptableObject for saved looks.
  - `WaterVisualTuner` drives the F4 panel. Ctrl+Alt+C/M/S selects a preset, and the panel has Reset / Print / Copy.
  - "Preset drives the waves" is off until a preset is picked, so the venue sea is the default. Turning it off restores the venue's own params.

## Tests
- New: `SeaLookTests` (σ-whitecap reachability, FoldRms unit, short-crestedness, wind override, swell, chop scale) and `WaterShaderCompileTests` (real D3D compile of every pass).
- Full EditMode run: 695 passed. The 10 failures already failed on the untouched branch (fleet benchmark, golden `hobie_j_jonswap`, `SteepSea` hobie16 clamp, venue props and draw calls).
