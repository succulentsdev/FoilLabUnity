# Sailing Audio System (Unity 6, AudioSource + AudioMixer)

## Architecture

```
Boat physics ──► IBoatAudioTelemetry.TryGetAudioData(out BoatAudioData)      (SimBoatAudioTelemetry for FoilLab)
                              │
                              ▼
              SailingAudioController  ◄── SailingAudioProfile (ScriptableObject: clips + AnimationCurves)
               │ 8 looping Voices (SmoothDamp volume/pitch/LPF)      │
               │  hull ×3, ocean, wind ×3, sail luff                 │
               └ one-shot logic (impact, tack/jibe, creak,           │
                  winch/rope/tiller, wave crests) ──► AudioOneShotPool (24 pooled 3D sources)
                              │
                              ▼
        AudioMixer: Master > Ambience | Hull | Wind | Sails | SFX
```

Existing `BoatAudio` (simple procedural version) is untouched; disable it when you use this system.

## Editor setup

1. **Mixer**: Assets > Create > Audio Mixer `BoatMix`. Under Master add groups **Ambience, Hull, Wind, Sails, SFX**.
   Suggested starting levels: Ambience -6 dB, Hull -4, Wind -6, Sails -4, SFX -2. Add a Duck Volume on Ambience sidechained from SFX (optional), and a Send/SFX Reverb only on SFX if wanted.
2. **Profile**: Assets > Create > FoilLab > Sailing Audio Profile. Assign clips to every `LoopLayer.clip` and the `OneShotSet.clips` arrays.
3. **Scene**: on the boat root (or child) add `SailingAudioController`, `SimBoatAudioTelemetry` (or your own `IBoatAudioTelemetry`). Drag the profile, the telemetry component, and the five mixer groups into the controller. `AudioOneShotPool` is auto-created; add one yourself to change capacity. Leave Listener empty to use `Camera.main` (the `AudioListener` should be on the camera).
4. **Clip import settings**
   - Loops: Load Type *Streaming* for long beds (ocean), *Compressed In Memory* for others; **mono** for wind (needed for panning) and for anything 3D; Vorbis ~Quality 70; seamless loops with no fade at the ends.
   - One-shots: *Decompress On Load* or *Compressed In Memory*, Preload Audio Data on, mono, short (< 3 s).
5. **Spatial blend**: loops are 2D by default (`spatialBlend = 0`), which is what gives stable beds and lets wind pan. Sail luff is 0.4 (slightly localised to the rig). One-shots are 3D (`1.0`) with Logarithmic rolloff, Doppler 0 (set by the pool). Tune `minDistance/maxDistance` per set.
6. **Curves** (X is always the normalised input 0..1):
   - *Volume*: Y 0..1. Hull crossfade: idle fades out by speed01 ≈ 0.4, cruise peaks ≈ 0.3–0.6, planing fades in from ≈ 0.4 and reaches 1 at 1.0. Overlap curves so the sum stays roughly constant.
   - *Pitch*: Y is a multiplier. 0.9 → 1.15 across the range is audible; > 1.5 sounds cartoonish.
   - *Lowpass*: Y 0..1, log-mapped between Min/Max Cutoff Hz. Start at 1 (open) and dip for heel/rear wind.
   - Set `maxBoatSpeed`, `maxWindSpeed`, `maxHeelDeg`, `maxWaveHeight` first; they define what "1.0" means for every curve.
7. **Tuning**: use Play mode, edit the profile live (changes apply immediately), and watch each group in the Audio Mixer window.

## Behaviour summary

| Layer | Input | Notes |
|---|---|---|
| Hull idle / cruise / planing | speed01 (fwd + weighted leeway) | pitch & LPF scaled by heel; ×`airborneHullKeep` when foiling |
| Ocean bed | max(SeaState, waveHeight/max) | |
| Wind low / mid / high | apparent wind speed | pan = sin(AWA + boatYaw − camYaw); whistle and LPF shaped by \|AWA\| |
| Sail luff | luff01 × `luffWindGate(aws01)` | |
| Hull slap / bow splash | upward jump in vertical velocity after a fall | force picks set + volume |
| Tack/jibe billow & snap | AWA side flip, then luff drops below `snapRefillLuff` | |
| Creaks | max(heel, turn-rate×speed, gust) | stress sets interval and volume |
| Winch / rope / tiller | `SheetTrimRate`, `RudderInput` rate | |
| Wave crests | sea01 | random ring around boat, biased windward |

## Clips to source / record

**Loops (seamless, 15–40 s):**
1. `hull_idle_lapping` — gentle water lapping on hull, no wake
2. `hull_cruise_bowwake` — steady bow wave / chuckle along hull
3. `hull_planing_foam` — fast hiss/roar of foamy planing water
4. `ocean_bed` — distant open-sea wash, no wind, no individual splashes
5. `wind_low_rumble` — mono, low-frequency wind body
6. `wind_mid_rush` — mono, broadband wind rush
7. `wind_high_whistle` — mono, wind whistling through rigging (stays tonal but not a pure sine)
8. `sail_luff_flog` — flapping sail loop, rhythmic but not metronomic

**One-shots (mono, 3–6 variations each unless noted):**
9. `hull_slap` ×4 — short wave slap on hull
10. `bow_splash` ×4 — heavy slam / splash, with spray tail
11. `wave_crest` ×5 — breaking/rolling wave passing, 1–3 s
12. `sail_billow` ×3 — fabric filling with a soft whump
13. `sail_snap` ×3 — crisp sail/boom snap on filling or jibe
14. `creak` ×6 — wood/fiberglass/rope creaks, mix lengths 0.5–2 s
15. `winch_ratchet` ×4 — single winch pawl clicks (loop is made by repetition)
16. `sheet_ease` ×3 — rope running through blocks/cleat
17. `sheet_tighten` ×2 — rope snugging and cleat grab
18. `tiller_move` ×3 — tiller/rudder movement, soft wood/rubber knock and water gurgle
