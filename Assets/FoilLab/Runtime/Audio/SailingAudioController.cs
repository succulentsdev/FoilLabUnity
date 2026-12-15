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
                float tv = _l.EvalVolume(input) * volMul;
                float tp = _l.EvalPitch(input) * pitchMul;
                float tc = _l.CutoffFrom01(Mathf.Clamp01(_l.EvalLowpass01(input) * cutMul01));
                _vol = Mathf.SmoothDamp(_vol, tv, ref _volV, _l.volumeSmooth, Mathf.Infinity, dt);
                _pit = Mathf.SmoothDamp(_pit, tp, ref _pitV, _l.pitchSmooth, Mathf.Infinity, dt);
                _cut = Mathf.SmoothDamp(_cut, tc, ref _cutV, _l.cutoffSmooth, Mathf.Infinity, dt);
                Src.volume = Mathf.Clamp01(_vol * master); Src.pitch = _pit; if (_lp != null) _lp.cutoffFrequency = _cut;
                // Fully faded out (menu / pause): stop the source outright so no residual hiss can leak through.
                if (master <= 0f) { if (Src.isPlaying) Src.Pause(); }
                else if (!Src.isPlaying) Src.UnPause();
            }
        }

        IBoatAudioTelemetry _tel;
        Voice _catCruise; float _impactCam = 1f, _camDist = 1f, _camDistV, _gullT = -1f;
        Voice _foilFar, _foilPov; float _povMix, _povMixV, _foilGate;
        Voice _pull, _shore, _rainL, _rainH, _idle, _cruise, _plane, _ocean, _wLow, _wMid, _wHigh, _luff;
        readonly float[] _next = new float[(int)Shot.Count];

        // state
        float _pan, _panV, _minVy, _prevRudder, _awsSlow, _creakT, _crestT, _winchT, _easeT, _prevTrim;
        public bool Muted { get; set; }
        public float Volume { get; set; } = 1f;
        readonly System.Collections.Generic.List<AudioClip> _owned = new System.Collections.Generic.List<AudioClip>(8);
        AudioClip _bow, _boom, _rig;
        Voice[] _voices;
        float _gain, _lastSlam, _sheetUntil;
        bool _gybe, _swing;
        int _side; float _flipTime = -99f; bool _flipPending, _flipJibe;
        float _hullDist, _hullDistV; bool _hauling;
        bool _primed, _rigFound; Transform _root;

        public void SetTelemetry(IBoatAudioTelemetry t) => _tel = t;

        void Awake()
        {
            if (FoilLabLaunch.DeferWorldForMenu) { enabled = false; return; }
            if (profile == null) { Debug.LogError("SailingAudioController: no profile assigned.", this); enabled = false; return; }
            if (_tel == null) _tel = telemetrySource as IBoatAudioTelemetry;
            if (boat == null) boat = transform;
            _root = boat;
            if (pool == null) { pool = GetComponentInChildren<AudioOneShotPool>(); if (pool == null) pool = gameObject.AddComponent<AudioOneShotPool>(); }

            var p = profile;
            _idle = new Voice(p.hullIdle, transform, hullGroup);
            _cruise = new Voice(p.hullCruise, transform, hullGroup, Fill(p.hullCruise, SailingNoiseClips.Wake));
            _plane = new Voice(p.hullPlaning, transform, hullGroup, Fill(p.hullPlaning, SailingNoiseClips.Planing));
            _ocean = new Voice(p.oceanBed, transform, ambienceGroup);
            _wLow = new Voice(p.windLow, transform, windGroup, Fill(p.windLow, SailingNoiseClips.WindLow));
            _wMid = new Voice(p.windMid, transform, windGroup, Fill(p.windMid, SailingNoiseClips.WindMid));
            _wHigh = new Voice(p.windHigh, transform, windGroup, Fill(p.windHigh, SailingNoiseClips.WindHigh));
            _luff = new Voice(p.sailLuff, transform, sailsGroup);
            _pull = new Voice(p.sheetPulleyLoop, transform, sailsGroup);
            _shore = new Voice(p.shoreline, transform, ambienceGroup);
            _rainL = new Voice(p.rainLight, transform, ambienceGroup);
            _rainH = new Voice(p.rainHeavy, transform, ambienceGroup);
            _foilFar = new Voice(p.foilDistant, transform, hullGroup);
            _foilPov = new Voice(p.foilPov, transform, hullGroup);
            _catCruise = new Voice(p.smallCatCruise, transform, hullGroup);
            _voices = new[] { _catCruise, _idle, _cruise, _plane, _ocean, _wLow, _wMid, _wHigh, _luff, _pull, _shore, _rainL, _rainH, _foilFar, _foilPov };
            if (p.synthesizeMissing)
            {
                if (p.waveImpacts) _bow = Own(SailingNoiseClips.Transient(SailingNoiseClips.Strike.Bow));
                _boom = Own(SailingNoiseClips.Transient(SailingNoiseClips.Strike.Boom));
                _rig = Own(SailingNoiseClips.Transient(SailingNoiseClips.Strike.Rig));
            }
        }

        AudioClip Own(AudioClip clip) { _owned.Add(clip); return clip; }
        AudioClip Fill(LoopLayer l, System.Func<AudioClip> make) => profile.synthesizeMissing && l.maxVolume > 0f && l.clip == null ? Own(make()) : null;

        void OnDisable()
        {
            _primed = false;
            _gain = 0;
            if (pool != null) pool.SetGain(0);
            if (_voices == null) return;
            foreach (var v in _voices)
                if (v.Src != null) { v.Src.volume = 0; v.Src.Pause(); }
        }

        void OnDestroy()
        {
            foreach (var clip in _owned) Destroy(clip);
            if (_voices == null) return;
            foreach (var v in _voices)
                if (v.Src != null) Destroy(v.Src.gameObject);
        }

        void Start() { if (_tel == null) Debug.LogWarning("SailingAudioController: telemetry source missing or doesn't implement IBoatAudioTelemetry.", this); }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || _tel == null) return;
            // Not live (menu / pause screen: adapter returns false): fade every loop to silence and skip one-shots.
            BoatAudioData d = default;
            bool live = Time.timeScale > 0f && _tel.TryGetAudioData(out d) && !Muted && Volume > 0f;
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
            float targetGain = live ? Mathf.Clamp01(Volume) * p.masterVolume : 0;
            _gain = Mathf.Lerp(_gain, targetGain, 1 - Mathf.Exp(-dt * 28));
            if (Mathf.Abs(_gain - targetGain) < .001f) _gain = targetGain;
            pool.SetGain(_gain);
            float master = _gain;
            float kt = Mathf.Abs(d.ForwardSpeed) / 0.514444f;
            float calm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.quietBelowKt, p.quietBelowKt + Mathf.Max(0.1f, p.quietFadeKt), kt));   // 0 under quietBelowKt

            // ── Camera distance: POV is close, chase/orbit far. Softens hull-borne sounds with distance. ──
            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            float rawDist = listener != null ? Vector3.Distance(listener.position, boat.position) : 1f;
            _camDist = Mathf.SmoothDamp(_camDist, rawDist, ref _camDistV, 0.4f, Mathf.Infinity, dt);
            float camGain = Mathf.Clamp01(p.cameraDistanceGain.Evaluate(_camDist));
            float camCut = Mathf.Clamp01(p.cameraDistanceLowpass.Evaluate(_camDist));
            // Bow slaps / splashes: only softened by distance, never below the floor.
            _impactCam = Mathf.Lerp(p.impactCameraFloor, 1f, camGain);

            // ── Hull: crossfading loops, pitch/LPF by heel, quieter when airborne ──
            float wet = Mathf.Lerp(1f, p.airborneHullKeep, Mathf.Clamp01(Mathf.Max(d.Airborne, d.HullLift)));
            // Helm-to-hull distance: gain falls and highs roll off the further the helm sits from the wetted hull.
            float target = d.HullDistance > 0.01f ? d.HullDistance : (_hullDist > 0f ? _hullDist : 1f);
            _hullDist = _hullDist <= 0f ? target : Mathf.SmoothDamp(_hullDist, target, ref _hullDistV, p.hullDistanceSmooth, Mathf.Infinity, dt);
            float dGain = Mathf.Max(0f, p.hullDistanceGain.Evaluate(_hullDist)), dCut = Mathf.Clamp01(p.hullDistanceLowpass.Evaluate(_hullDist));
            float immersion = wet;
            wet *= Mathf.Clamp(dGain, .55f, 1.1f);
            float hPitch = p.heelPitch.Evaluate(heel01), hCut = Mathf.Clamp01(p.heelLowpass.Evaluate(heel01)) * dCut;
            // Water lapping: full 0..waterSlapMaxKt, fading out over waterFadeKt after that.
            // Catamarans: slap only 0-3 kt, and it falls away with camera distance (quiet from high above the boat).
            float slapMax = d.SmallCat ? p.catSlapMaxKt : p.waterSlapMaxKt, slapFade = d.SmallCat ? p.catSlapFadeKt : p.waterFadeKt;
            float slapMul = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(slapMax, slapMax + Mathf.Max(0.1f, slapFade), kt));
            float slapCam = Mathf.Lerp(p.slapCameraFloor, 1f, camGain);
            _idle.Tick(0f, wet * slapMul * slapCam, hPitch, hCut * Mathf.Lerp(.6f, 1f, camCut), master, dt);
            hPitch *= (.79f + .46f * speed01) * (.92f + .08f * immersion);
            hCut *= .53f + .29f * speed01 + .09f * immersion;
            _cruise.Tick(speed01, wet * calm, hPitch, hCut, master, dt);
            _plane.Tick(speed01, wet * calm, hPitch, hCut, master, dt);

            // ── Small-cat cruise (displacement, ~1-4 kt): in the water only, mostly audible from the helm ──
            float cruiseKt = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.catCruiseFadeOutStartKt, p.catCruiseFadeOutEndKt, kt));
            float riseKt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, Mathf.Max(0.4f, p.catCruiseFullKt), kt));
            float catOn = d.SmallCat && !d.Capsized ? riseKt * cruiseKt * Mathf.Lerp(1f, p.airborneHullKeep, Mathf.Clamp01(d.Airborne)) : 0f;
            float catPitch = Mathf.Lerp(p.catCruisePitch.x, p.catCruisePitch.y, Mathf.InverseLerp(1f, p.catCruiseTopKt, kt));
            float catSpeed = Mathf.Lerp(.5f, 1.15f, Mathf.InverseLerp(1f, p.catCruiseTopKt, kt));   // a little louder as it speeds up
            _catCruise.Tick(0f, catOn * camGain * catSpeed, catPitch, camCut, master, dt);

            // ── Foil flight: chase recording vs POV recording, crossfaded by camera; only while the hulls are clear ──
            float lift01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.foilLiftStart, p.foilLiftFull, d.FoilLift));
            float flight01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, d.Airborne));
            float foilTarget = d.FoilCraft && !d.Capsized ? Mathf.Max(lift01, flight01) * (1f - Mathf.Clamp01(d.FoilBreach)) : 0f;
            // Quick to start (no dead lead-in), slow to leave (a ventilating foil trails off, it doesn't cut).
            float foilTau = foilTarget > _foilGate ? p.foilAttackSeconds : p.foilReleaseSeconds;
            _foilGate += (foilTarget - _foilGate) * (1f - Mathf.Exp(-dt / Mathf.Max(0.01f, foilTau)));
            float foilOn = _foilGate;
            _povMix = Mathf.SmoothDamp(_povMix, d.PovCamera ? 1f : 0f, ref _povMixV, Mathf.Max(0.05f, p.foilCameraFade), Mathf.Infinity, dt);
            _foilFar.Tick(speed01, foilOn * (1f - _povMix), 1f, 1f, master, dt);
            _foilPov.Tick(speed01, foilOn * _povMix, 1f, 1f, master, dt);

            // ── Ocean bed ──
            _ocean.Tick(sea01, calm, 1f, 1f, master, dt);

            // ── Wind (apparent) ──
            float wCut = Mathf.Clamp01(p.windAngleLowpass.Evaluate(awaAbs01));
            _wLow.Tick(aws01, 1f, 1f, wCut * .76f, master, dt);
            _wMid.Tick(aws01, 1f, .9f + .2f * aws01, wCut * .71f, master, dt);
            _wHigh.Tick(aws01, Mathf.Max(0f, p.windAngleWhistle.Evaluate(awaAbs01)), 1f, wCut, master, dt);
            UpdateWindPan(d.ApparentWindAngle, dt);

            // ── Shoreline + rain ──
            float shore01 = Mathf.Clamp01(d.ShoreProximity), rain01 = Mathf.Clamp01(d.Rain);
            _shore.Tick(shore01, 1f, 1f, 1f, master, dt);
            _rainL.Tick(rain01, 1f, 1f, 1f, master, dt);
            _rainH.Tick(rain01, 1f, 1f, 1f, master, dt);

            // ── Sail luff ──
            _luff.Tick(luff01, Mathf.Clamp01(p.luffWindGate.Evaluate(aws01)), 1f, 1f, master, dt);

            // Pulley: a seamless rope/ratchet loop that follows the haul. Restart it from the top each time it has faded out.
            if (live && !_primed) { Prime(d); _primed = true; }
            if (live) DetectSailSnap(d, p, now, aws01, luff01, speed01);
            bool pulling = live && !d.Capsized && ((d.SheetingIn && d.SmallCat) || now < _sheetUntil);
            if (pulling && !_hauling && _pull.Src.volume < 0.01f && _pull.Src.clip != null) _pull.Src.timeSamples = 0;
            _hauling = pulling;
            _pull.Tick(pulling ? 1f : 0f, .56f, 1f + .12f * Mathf.Clamp01(d.SwingRate), .85f, master, dt);

            // ── One-shots ──
            if (!live) return;

            if (p.waveImpacts) DetectImpact(d, p, now, wet, Mathf.Min(1f, dGain));

            UpdateSeagulls(d, p, dt, aws01);
            UpdateCreaks(d, p, now, dt, speed01, heel01);
            UpdateControls(d, p, now, dt, speed01);
            if (p.waveImpacts && calm > 0.05f) UpdateCrests(d, p, dt, sea01);
            _prevRudder = d.RudderInput; _prevTrim = d.SheetTrimRate;
        }

        /// <summary>Call when a spinnaker / gennaker is hoisted (smaller boats, under ~50 ft). The sim has no spinnaker yet.</summary>
        public void PlaySpinnakerUnfurl()
        {
            if (profile == null || pool == null) return;
            Fire(profile.spinnakerUnfurl, boat.TransformPoint(profile.sailOffset), 1f, sailsGroup);
        }

        void Prime(in BoatAudioData d)
        {
            _minVy = d.VerticalVelocity; _prevRudder = d.RudderInput; _awsSlow = d.ApparentWindSpeed;
            _side = BoomSide(d.BoomAngle);
            _lastSlam = d.Slam;
            _gybe = d.GybeSlam;
            _swing = d.Maneuver != 0;
            _flipPending = false;
            _sheetUntil = 0;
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
            bool entry = d.Slam > .26f && d.Slam - _lastSlam > .055f;
            _lastSlam = d.Slam;
            if (!entry && (rise < p.impactDeltaVMin || _minVy > -p.impactMinDownSpeed)) return;
            _minVy = vy;                                                              // consume the event
            if (wet < 0.5f * Mathf.Max(0.05f, distGain) || d.Capsized || now < _next[(int)Shot.Impact]) return;
            _next[(int)Shot.Impact] = now + Mathf.Max(.38f, p.impactCooldown);

            float force = entry ? d.Slam : Mathf.InverseLerp(p.impactDeltaVMin, p.impactDeltaVMax, rise);
            var set = force >= p.bowSplashForce && p.bowSplash.HasClips ? p.bowSplash : p.hullSlap;
            if (!set.HasClips)
                pool.Play(_bow, boat.TransformPoint(p.bowOffset), (.15f + .54f * force) * wet * _impactCam, Random.Range(.88f, 1.1f), sfxGroup, .52f);
            else Fire(set, boat.TransformPoint(p.bowOffset), p.impactVolume.Evaluate(force) * distGain * _impactCam, sfxGroup);
        }

        // ───────── Tack / jibe: wind side flips → wait for the sail to refill → billow (tack) / snap (jibe) ─────────
        static int BoomSide(float angle) => Mathf.Abs(angle) < 3f ? 0 : angle > 0 ? 1 : -1;

        void DetectSailSnap(in BoatAudioData d, SailingAudioProfile p, float now, float aws01, float luff01, float speed01)
        {
            int side = BoomSide(d.BoomAngle);
            bool cross = side != 0 && _side != 0 && side != _side;
            bool start = d.Maneuver != 0 && !_swing;
            bool slam = d.GybeSlam && !_gybe;
            if (side != 0) _side = side;
            _gybe = d.GybeSlam;
            _swing = d.Maneuver != 0;
            if (d.Capsized || aws01 < p.snapMinWind01) { _flipPending = false; return; }

            if ((start || cross || slam) && now >= _next[(int)Shot.Snap] && (!_flipPending || start))
            {
                _flipPending = true;
                _flipTime = now;
                _flipJibe = d.Maneuver == 2 || slam || Mathf.Abs(d.ApparentWindAngle) > 110;
                _sheetUntil = now + (_flipJibe ? .41f : .26f);
                _next[(int)Shot.Snap] = now + 1.25f;
                pool.Play(_boom, boat.TransformPoint(p.cockpitOffset), (.19f + .35f * aws01) * (_flipJibe ? 1 : .7f),
                    Random.Range(.92f, 1.09f), sailsGroup, .48f);
            }
            if (!_flipPending) return;
            float elapsed = now - _flipTime;
            if (elapsed > p.snapWindowSeconds) { _flipPending = false; return; }
            if (elapsed < .18f || (!d.GybeSlam && (luff01 > p.snapRefillLuff || d.SwingRate > .3f))) return;
            _flipPending = false;
            // Fill strength follows the wind and how fast the boat is going; louder (and a touch higher) when both are up.
            float fill = Mathf.Clamp01(p.fillWindWeight * aws01 + (1f - p.fillWindWeight) * speed01);
            Fire(_flipJibe || aws01 >= p.snapStrongWind01 ? p.sailSnap : p.sailBillow,
                boat.TransformPoint(p.sailOffset), fill, sailsGroup, .92f + .16f * fill, p.sailFillGain);
        }

        // A lone gull call from a random bearing every 35-75 s (first one after 8-25 s). Skipped in rain / strong wind / capsize.
        void UpdateSeagulls(in BoatAudioData d, SailingAudioProfile p, float dt, float aws01)
        {
            if (!p.seagull.HasClips) return;
            if (_gullT < 0f) _gullT = Random.Range(8f, 25f);
            _gullT -= dt;
            if (_gullT > 0f) return;
            _gullT = Random.Range(p.seagullInterval.x, p.seagullInterval.y);
            if (d.Capsized || d.Rain > p.seagullMaxRain || aws01 > p.seagullMaxWind01) return;
            Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            Vector3 at = boat.position + dir * Random.Range(p.seagullRadius.x, p.seagullRadius.y) + Vector3.up * Random.Range(p.seagullHeight.x, p.seagullHeight.y);
            Fire(p.seagull, at, Random.value, ambienceGroup);
        }

        void UpdateCreaks(in BoatAudioData d, SailingAudioProfile p, float now, float dt, float speed01, float heel01)
        {
            _awsSlow = Mathf.Lerp(_awsSlow, d.ApparentWindSpeed, 1f - Mathf.Exp(-dt / 1.5f));
            float gust = Mathf.Max(0f, d.ApparentWindSpeed - _awsSlow);
            float s = Mathf.InverseLerp(p.creakGustDelta * .5f, p.creakGustDelta * 2f, gust)
                * Mathf.Clamp01(heel01 + speed01) * (1f - d.SailLuff);
            _creakT -= dt;
            if (s < 0.05f || _creakT > 0f || d.Capsized) return;
            _creakT = 4f + Mathf.Lerp(p.creakInterval.y, p.creakInterval.x, s) * Random.Range(0.7f, 1.3f);
            Vector3 at = boat.TransformPoint(new Vector3(Random.Range(-1f, 1f), 0.5f, Random.Range(-2f, 2f)));
            if (p.creak.HasClips) Fire(p.creak, at, s, sfxGroup);
            else pool.Play(_rig, at, .08f + .24f * s, Random.Range(.83f, 1.1f), sfxGroup, .45f);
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
        void Fire(OneShotSet set, Vector3 pos, float intensity, AudioMixerGroup group, float pitchMul = 1f, float gain = 1f)
        {
            if (set == null || !set.HasClips) return;
            float v = Mathf.Min(1f, Mathf.Lerp(set.volume.x, set.volume.y, Mathf.Clamp01(intensity)) * gain);
            float pt = Random.Range(set.pitch.x, set.pitch.y) * pitchMul;
            pool.Play(set.Pick(), pos, v, pt, group, set.spatialBlend, set.minDistance, set.maxDistance);
        }
    }
}
