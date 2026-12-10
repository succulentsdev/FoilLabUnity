// SailingAudioController.cs — drives every sailing audio layer from IBoatAudioTelemetry + a SailingAudioProfile.
// Put it on the boat (or an empty child). Assign: Profile, Telemetry Source, mixer groups. Pool is auto-created if missing.
// Loops are SmoothDamped (volume, pitch, cutoff); one-shots go through AudioOneShotPool. No per-frame allocations.
using UnityEngine;
using UnityEngine.Audio;

namespace FoilLab.SailingAudio
{
    [DisallowMultipleComponent]
    public sealed class SailingAudioController : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] SailingAudioProfile profile;
        [Tooltip("Any MonoBehaviour implementing IBoatAudioTelemetry. Or call SetTelemetry() from code.")]
        [SerializeField] MonoBehaviour telemetrySource;
        [Tooltip("Boat transform for emitter positions and wind panning. Defaults to this transform.")]
        [SerializeField] Transform boat;
        [Tooltip("Camera / listener used for wind panning. Defaults to Camera.main.")]
        [SerializeField] Transform listener;
        [SerializeField] AudioOneShotPool pool;

        [Header("Mixer groups (Master > Ambience, Hull, Wind, Sails, SFX)")]
        [SerializeField] AudioMixerGroup ambienceGroup, hullGroup, windGroup, sailsGroup, sfxGroup;

        enum Shot { Impact, Crest, Billow, Snap, Creak, Winch, Ease, Tighten, Tiller, Count }

        sealed class Voice
        {
            readonly LoopLayer _l; public readonly AudioSource Src; readonly AudioLowPassFilter _lp;
            float _vol, _volV, _pit = 1f, _pitV, _cut = 22000f, _cutV;

            public Voice(LoopLayer layer, Transform parent, AudioMixerGroup group, AudioClip fallback = null)
            {
                _l = layer;
                var go = new GameObject("Loop_" + layer.name);
                go.transform.SetParent(parent, false);
                Src = go.AddComponent<AudioSource>();
#if !UNITY_WEBGL || UNITY_EDITOR
                _lp = go.AddComponent<AudioLowPassFilter>();
#else
                _lp = null;
#endif
                Src.clip = layer.clip != null ? layer.clip : fallback; Src.loop = true; Src.playOnAwake = false; Src.volume = 0f;
                Src.spatialBlend = layer.spatialBlend; Src.dopplerLevel = 0f; Src.outputAudioMixerGroup = group;
                Src.minDistance = 3f; Src.maxDistance = 80f;
                if (Src.clip != null)
                {
                    if (Src.clip.samples > 0) Src.timeSamples = Random.Range(0, Src.clip.samples);   // de-phase layers that share a loop length
                    Src.Play();
                }
            }

            public void Tick(float input, float volMul, float pitchMul, float cutMul01, float master, float dt)
            {
                if (Src.clip == null) return;
                float tv = _l.EvalVolume(input) * volMul * master;
                float tp = _l.EvalPitch(input) * pitchMul;
                float tc = _l.CutoffFrom01(Mathf.Clamp01(_l.EvalLowpass01(input) * cutMul01));
                _vol = Mathf.SmoothDamp(_vol, tv, ref _volV, _l.volumeSmooth, Mathf.Infinity, dt);
                _pit = Mathf.SmoothDamp(_pit, tp, ref _pitV, _l.pitchSmooth, Mathf.Infinity, dt);
                _cut = Mathf.SmoothDamp(_cut, tc, ref _cutV, _l.cutoffSmooth, Mathf.Infinity, dt);
                Src.volume = Mathf.Clamp01(_vol); Src.pitch = _pit; if (_lp != null) _lp.cutoffFrequency = _cut;
                // Fully faded out (menu / pause): stop the source outright so no residual hiss can leak through.
                if (master <= 0f && _vol < 0.002f) { if (Src.isPlaying) Src.Pause(); }
                else if (!Src.isPlaying) Src.UnPause();
            }
        }

        IBoatAudioTelemetry _tel;
        Voice _water, _shore, _rainL, _rainH, _idle, _cruise, _plane, _ocean, _wLow, _wMid, _wHigh, _luff;
        readonly float[] _next = new float[(int)Shot.Count];

        // state
        float _pan, _panV, _minVy, _prevRudder, _awsSlow, _creakT, _crestT, _winchT, _easeT, _prevTrim;
        int _awaSide; float _flipTime = -99f; bool _flipPending, _flipJibe, _sawLuff;
        float _hullDist, _hullDistV, _pulleyT; bool _hauling;
        bool _primed, _rigFound; Transform _root;

        public void SetTelemetry(IBoatAudioTelemetry t) => _tel = t;

        void Awake()
        {
            if (profile == null) { Debug.LogError("SailingAudioController: no profile assigned.", this); enabled = false; return; }
            if (_tel == null) _tel = telemetrySource as IBoatAudioTelemetry;
            if (boat == null) boat = transform;
            _root = boat;
            if (pool == null) { pool = GetComponentInChildren<AudioOneShotPool>(); if (pool == null) pool = new GameObject("AudioOneShotPool").AddComponent<AudioOneShotPool>(); }

            var p = profile;
            _water = new Voice(p.waterStatic, transform, hullGroup);
            _idle = new Voice(p.hullIdle, transform, hullGroup);
            _cruise = new Voice(p.hullCruise, transform, hullGroup, Fill(p.hullCruise, SailingNoiseClips.Wake));
            _plane = new Voice(p.hullPlaning, transform, hullGroup, Fill(p.hullPlaning, SailingNoiseClips.Planing));
            _ocean = new Voice(p.oceanBed, transform, ambienceGroup);
            _wLow = new Voice(p.windLow, transform, windGroup, Fill(p.windLow, SailingNoiseClips.WindLow));
            _wMid = new Voice(p.windMid, transform, windGroup, Fill(p.windMid, SailingNoiseClips.WindMid));
            _wHigh = new Voice(p.windHigh, transform, windGroup, Fill(p.windHigh, SailingNoiseClips.WindHigh));
            _luff = new Voice(p.sailLuff, transform, sailsGroup);
            _shore = new Voice(p.shoreline, transform, ambienceGroup);
            _rainL = new Voice(p.rainLight, transform, ambienceGroup);
            _rainH = new Voice(p.rainHeavy, transform, ambienceGroup);
        }

        // Synthesised stand-in when a layer has no recorded clip (profile.synthesizeMissing).
        AudioClip Fill(LoopLayer l, System.Func<AudioClip> make) => profile.synthesizeMissing && l.clip == null ? make() : null;

        void Start() { if (_tel == null) Debug.LogWarning("SailingAudioController: telemetry source missing or doesn't implement IBoatAudioTelemetry.", this); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || _tel == null) return;
            // Not live (menu / pause screen: adapter returns false): fade every loop to silence and skip one-shots.
            bool live = _tel.TryGetAudioData(out var d);
            if (!live) { d = default; _primed = false; }
            var p = profile;
            float now = Time.time;
            // FoilLab: BoatRigView builds a moving child named "BoatRig" at runtime; the "Boat" object itself stays at the origin.
            if (!_rigFound) { var rig = _root.Find("BoatRig"); if (rig != null) { boat = rig; _rigFound = true; } }
            transform.position = boat.position;   // 3D loops (sail luff) sit on the boat

            // ── Normalised inputs ──
            float lat = Mathf.Abs(d.LateralSpeed) * p.lateralSpeedWeight;
            float speed01 = Mathf.Clamp01(Mathf.Sqrt(d.ForwardSpeed * d.ForwardSpeed + lat * lat) / p.maxBoatSpeed);
            float aws01 = Mathf.Clamp01(d.ApparentWindSpeed / p.maxWindSpeed);
            float heel01 = Mathf.Clamp01(Mathf.Abs(d.HeelAngle) / p.maxHeelDeg);
            float sea01 = Mathf.Clamp01(Mathf.Max(d.SeaState, d.WaveHeight / p.maxWaveHeight));
            float luff01 = d.Capsized ? 0f : Mathf.Clamp01(d.SailLuff);
            float awaAbs01 = Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(0f, d.ApparentWindAngle)) / 180f);
            float master = live ? p.masterVolume : 0f;
            float kt = Mathf.Abs(d.ForwardSpeed) / 0.514444f;
            float calm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.quietBelowKt, p.quietBelowKt + Mathf.Max(0.1f, p.quietFadeKt), kt));   // 0 under quietBelowKt

            // ── Hull: crossfading loops, pitch/LPF by heel, quieter when airborne ──
            float wet = Mathf.Lerp(1f, p.airborneHullKeep, Mathf.Clamp01(d.Airborne));
            // Helm-to-hull distance: gain falls and highs roll off the further the helm sits from the wetted hull.
            float target = d.HullDistance > 0.01f ? d.HullDistance : (_hullDist > 0f ? _hullDist : 1f);
            _hullDist = _hullDist <= 0f ? target : Mathf.SmoothDamp(_hullDist, target, ref _hullDistV, p.hullDistanceSmooth, Mathf.Infinity, dt);
            float dGain = Mathf.Max(0f, p.hullDistanceGain.Evaluate(_hullDist)), dCut = Mathf.Clamp01(p.hullDistanceLowpass.Evaluate(_hullDist));
            wet *= dGain;
            float hPitch = p.heelPitch.Evaluate(heel01), hCut = Mathf.Clamp01(p.heelLowpass.Evaluate(heel01)) * dCut;
            // Still water 0..waterStaticMaxKt; recorded slap takes over there and runs to waterSlapMaxKt.
            float fk = Mathf.Max(0.1f, p.waterFadeKt);
            float staticMul = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.waterStaticMaxKt, p.waterStaticMaxKt + fk, kt));
            float slapMul = Mathf.Lerp(p.waterSlapUnderStatic, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, p.waterStaticMaxKt + fk, kt)))
                          * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.waterSlapMaxKt, p.waterSlapMaxKt + fk, kt)));
            if (_water.Src.clip == null) slapMul = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.waterSlapMaxKt, p.waterSlapMaxKt + fk, kt));   // no static clip yet: slap plays 0..max as before
            // Recorded beside the hull: scale by helm distance relative to the recording distance (never louder than recorded).
            float refGain = Mathf.Max(0.01f, p.hullDistanceGain.Evaluate(p.waterStaticRecordDistance));
            float refCut = Mathf.Max(0.01f, Mathf.Clamp01(p.hullDistanceLowpass.Evaluate(p.waterStaticRecordDistance)));
            float stGain = Mathf.Min(1f, dGain / refGain), stCut = Mathf.Clamp01(dCut / refCut);
            float airMul = Mathf.Lerp(1f, p.airborneHullKeep, Mathf.Clamp01(d.Airborne));
            _water.Tick(0f, airMul * stGain * staticMul, hPitch, Mathf.Clamp01(Mathf.Clamp01(p.heelLowpass.Evaluate(heel01)) * stCut), master, dt);
            _idle.Tick(0f, wet * slapMul, hPitch, hCut, master, dt);
            _cruise.Tick(speed01, wet * calm, hPitch, hCut, master, dt);
            _plane.Tick(speed01, wet * calm, hPitch, hCut, master, dt);

            // ── Ocean bed ──
            _ocean.Tick(sea01, calm, 1f, 1f, master, dt);

            // ── Wind (apparent) ──
            float wCut = Mathf.Clamp01(p.windAngleLowpass.Evaluate(awaAbs01));
            _wLow.Tick(aws01, calm, 1f, wCut, master, dt);
            _wMid.Tick(aws01, calm, 1f, wCut, master, dt);
            _wHigh.Tick(aws01, calm * Mathf.Max(0f, p.windAngleWhistle.Evaluate(awaAbs01)), 1f, wCut, master, dt);
            UpdateWindPan(d.ApparentWindAngle, dt);

            // ── Shoreline + rain ──
            float shore01 = Mathf.Clamp01(d.ShoreProximity), rain01 = Mathf.Clamp01(d.Rain);
            _shore.Tick(shore01, 1f, 1f, 1f, master, dt);
            _rainL.Tick(rain01, 1f, 1f, 1f, master, dt);
            _rainH.Tick(rain01, 1f, 1f, 1f, master, dt);

            // ── Sail luff ──
            _luff.Tick(luff01, Mathf.Clamp01(p.luffWindGate.Evaluate(aws01)), 1f, 1f, master, dt);

            // ── One-shots ──
            if (!live) return;
            if (!_primed) { Prime(d); _primed = true; }
            DetectImpact(d, p, now, wet, Mathf.Min(1f, dGain));
            DetectSailSnap(d, p, now, aws01, luff01);
            UpdateCreaks(d, p, now, dt, speed01, heel01);
            UpdateControls(d, p, now, dt, speed01);
            if (calm > 0.05f) UpdateCrests(d, p, dt, sea01);
            _prevRudder = d.RudderInput; _prevTrim = d.SheetTrimRate;
        }

        void Prime(in BoatAudioData d)
        {
            _minVy = d.VerticalVelocity; _prevRudder = d.RudderInput; _awsSlow = d.ApparentWindSpeed;
            _awaSide = d.ApparentWindAngle >= 0f ? 1 : -1;
            _creakT = Random.Range(0.5f, 2f);
        }

        // Wind direction relative to the CAMERA: angle = AWA + boatYaw - cameraYaw (clockwise degrees), pan = sin(angle).
        void UpdateWindPan(float awa, float dt)
        {
            var p = profile;
            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            float camYaw = listener != null ? listener.eulerAngles.y : boat.eulerAngles.y;
            float rel = (awa + boat.eulerAngles.y - camYaw) * Mathf.Deg2Rad;
            float target = Mathf.Sin(rel) * p.windPanAmount;
            _pan = Mathf.SmoothDamp(_pan, target, ref _panV, p.windPanSmooth, Mathf.Infinity, dt);
            if (p.windLow.spatialBlend <= 0f) _wLow.Src.panStereo = _pan;
            if (p.windMid.spatialBlend <= 0f) _wMid.Src.panStereo = _pan;
            if (p.windHigh.spatialBlend <= 0f) _wHigh.Src.panStereo = _pan;
        }

        // ───────── Hull slap / bow splash: a big upward jump in vertical velocity right after falling = the hull hit water ─────────
        void DetectImpact(in BoatAudioData d, SailingAudioProfile p, float now, float wet, float distGain)
        {
            float vy = d.VerticalVelocity;
            _minVy = Mathf.Min(vy, _minVy + p.impactMemoryRelax * Time.deltaTime);   // remembered downward peak, relaxes upward
            float rise = vy - _minVy;
            if (rise < p.impactDeltaVMin || _minVy > -p.impactMinDownSpeed) return;
            _minVy = vy;                                                              // consume the event
            if (wet < 0.5f * Mathf.Max(0.05f, distGain) || d.Capsized || now < _next[(int)Shot.Impact]) return;
            _next[(int)Shot.Impact] = now + p.impactCooldown;

            float force = Mathf.InverseLerp(p.impactDeltaVMin, p.impactDeltaVMax, rise);
            var set = force >= p.bowSplashForce && p.bowSplash.HasClips ? p.bowSplash : p.hullSlap;
            Fire(set, boat.TransformPoint(p.bowOffset), p.impactVolume.Evaluate(force) * distGain, sfxGroup);
        }

        // ───────── Tack / jibe: wind side flips → wait for the sail to refill → billow (tack) / snap (jibe) ─────────
        void DetectSailSnap(in BoatAudioData d, SailingAudioProfile p, float now, float aws01, float luff01)
        {
            float awa = Mathf.DeltaAngle(0f, d.ApparentWindAngle);
            if (Mathf.Abs(awa) > 5f && (awa >= 0f ? 1 : -1) != _awaSide)               // 5° hysteresis around the bow/stern
            {
                _awaSide = awa >= 0f ? 1 : -1;
                _flipTime = now; _flipPending = true; _sawLuff = false; _flipJibe = Mathf.Abs(awa) > 110f;
            }
            if (!_flipPending) return;
            if (now - _flipTime > p.snapWindowSeconds || d.Capsized) { _flipPending = false; return; }
            if (luff01 > 0.4f) _sawLuff = true;
            bool refilled = luff01 < p.snapRefillLuff && (_sawLuff || now - _flipTime > 0.6f);
            if (!refilled) return;

            _flipPending = false;
            if (aws01 < p.snapMinWind01) return;
            Vector3 at = boat.TransformPoint(p.sailOffset);
            float vol = Mathf.Lerp(0.4f, 1f, aws01);
            if (_flipJibe) Fire(p.sailSnap, at, vol, sailsGroup);
            else
            {
                Fire(p.sailBillow, at, vol, sailsGroup);
                if (aws01 >= p.snapStrongWind01) Fire(p.sailSnap, at, vol * 0.8f, sailsGroup);
            }
        }

        // ───────── Creaks: heel, sharp turns at speed, gusts → highest stress sets the creak rate and loudness ─────────
        void UpdateCreaks(in BoatAudioData d, SailingAudioProfile p, float now, float dt, float speed01, float heel01)
        {
            _awsSlow = Mathf.Lerp(_awsSlow, d.ApparentWindSpeed, 1f - Mathf.Exp(-dt / 1.5f));
            float gust = Mathf.Max(0f, d.ApparentWindSpeed - _awsSlow);
            float turn = Mathf.Abs(d.RudderInput - _prevRudder) / dt * speed01;
            float s = Mathf.Max(
                Mathf.InverseLerp(p.creakHeelStart, 1f, heel01),
                Mathf.InverseLerp(p.creakTurnRate * 0.5f, p.creakTurnRate * 2f, turn),
                Mathf.InverseLerp(p.creakGustDelta * 0.5f, p.creakGustDelta * 2f, gust));

            _creakT -= dt;
            if (s < 0.05f || _creakT > 0f || d.Capsized) return;
            _creakT = Mathf.Lerp(p.creakInterval.y, p.creakInterval.x, s) * Random.Range(0.7f, 1.3f);
            Vector3 at = boat.TransformPoint(new Vector3(Random.Range(-1f, 1f), 0.5f, Random.Range(-2f, 2f)));
            Fire(p.creak, at, s, sfxGroup);
        }

        // ───────── Winch ratchet (hauling), rope run (easing), tighten (stop hauling), tiller movement ─────────
        void UpdateControls(in BoatAudioData d, SailingAudioProfile p, float now, float dt, float speed01)
        {
            Vector3 at = boat.TransformPoint(p.cockpitOffset);
            float trim = d.SheetTrimRate, dz = p.controlDeadzone;
            _winchT -= dt; _easeT -= dt;
            if (trim > dz)
            {
                if (_winchT <= 0f)
                {
                    _winchT = Mathf.Lerp(p.winchInterval.y, p.winchInterval.x, trim);
                    Fire(p.winchRatchet, at, trim, sailsGroup, 0.9f + 0.25f * trim);
                }
            }
            else if (trim < -dz && _easeT <= 0f)
            {
                _easeT = p.easeInterval;
                Fire(p.sheetEase, at, -trim, sailsGroup);
            }
            // Pulley: once per sheeting-in action (rising edge), then at least pulleyCooldown s before it can play again.
            if (trim <= dz) _hauling = false;
            else if (!_hauling && trim >= p.pulleyStartTrim)
            {
                _hauling = true;
                if (d.SmallCat && !d.Capsized && now >= _pulleyT) { _pulleyT = now + p.pulleyCooldown; Fire(p.sheetPulley, at, 1f, sailsGroup); }
            }
            if (_prevTrim > dz && trim <= dz) Fire(p.sheetTighten, at, _prevTrim, sailsGroup);

            float rate = Mathf.Abs(d.RudderInput - _prevRudder) / dt;
            if (rate > p.tillerRate && speed01 > 0.03f && now >= _next[(int)Shot.Tiller])
            {
                _next[(int)Shot.Tiller] = now + p.tillerCooldown;
                Fire(p.tillerMove, boat.TransformPoint(p.cockpitOffset + new Vector3(0f, 0f, -0.8f)), Mathf.Clamp01(rate / (p.tillerRate * 3f)), sfxGroup);
            }
        }

        // ───────── Spatialised breaking crests around the boat ─────────
        void UpdateCrests(in BoatAudioData d, SailingAudioProfile p, float dt, float sea01)
        {
            _crestT -= dt;
            if (sea01 < 0.03f || _crestT > 0f || !p.waveCrest.HasClips) return;
            _crestT = Mathf.Max(0.2f, p.crestInterval.Evaluate(sea01)) * Random.Range(0.6f, 1.4f);

            float az;   // world yaw, degrees clockwise from +Z
            if (Random.value < p.crestWindwardBias) az = boat.eulerAngles.y + d.ApparentWindAngle + Random.Range(-60f, 60f);
            else az = Random.Range(0f, 360f);
            float r = Random.Range(p.crestRadius.x, p.crestRadius.y);
            Vector3 dir = Quaternion.Euler(0f, az, 0f) * Vector3.forward;
            Fire(p.waveCrest, boat.position + dir * r, Mathf.Lerp(0.3f, 1f, sea01) * Random.Range(0.6f, 1f), ambienceGroup);
        }

        // Scales between the set's volume range by intensity (0..1), randomises pitch (× pitchMul), plays via the pool.
        void Fire(OneShotSet set, Vector3 pos, float intensity, AudioMixerGroup group, float pitchMul = 1f)
        {
            if (set == null || !set.HasClips) return;
            float v = Mathf.Lerp(set.volume.x, set.volume.y, Mathf.Clamp01(intensity)) * profile.masterVolume;
            float pt = Random.Range(set.pitch.x, set.pitch.y) * pitchMul;
            pool.Play(set.Pick(), pos, v, pt, group, set.spatialBlend, set.minDistance, set.maxDistance);
        }
    }
}
