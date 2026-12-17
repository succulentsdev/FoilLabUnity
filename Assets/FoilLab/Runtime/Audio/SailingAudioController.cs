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
        [Tooltip("FoilLab's boat rig points its bow along local +X with starboard along -Z (SimToUnity mirrors Z). Untick for a boat whose bow is +Z and starboard +X. Profile offsets are always written x = starboard, y = up, z = forward.")]
        [SerializeField] bool bowAlongX = true;

        [Header("Mixer groups (Master > Ambience, Hull, Wind, Sails, SFX)")]
        [SerializeField] AudioMixerGroup ambienceGroup, hullGroup, windGroup, sailsGroup, sfxGroup;

        enum Shot { Impact, Crest, Billow, Snap, Creak, Winch, Ease, Tighten, Tiller, Count }

        sealed class Voice
        {
            readonly LoopLayer _l; public readonly AudioSource Src; readonly AudioLowPassFilter _lp;
            float _vol, _volV, _pit = 1f, _pitV, _cut = 22000f, _cutV;

            public Voice(LoopLayer layer, Transform parent, AudioMixerGroup group, AudioClip fallback = null, string suffix = "")
            {
                _l = layer;
                var go = new GameObject("Loop_" + layer.name + suffix);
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

            public void SetPan(float pan) { if (_l.spatialBlend <= 0f) Src.panStereo = pan; }

            // Second copy of the same loop: start it half a loop away from the first so the two never line up.
            public void Offset(Voice from)
            {
                var c = Src.clip;
                if (c != null && c.samples > 0 && from.Src.clip == c) Src.timeSamples = (from.Src.timeSamples + c.samples / 2) % c.samples;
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
        Voice _cruiseR, _planeR, _spray, _vent; float _duckEnv, _loadSlow;
        float _mHull = 1f, _mWind = 1f, _mSails = 1f, _mAmb = 1f, _mSfx = 1f;
        float Mix(AudioMixerGroup g) => g != null && g == sailsGroup ? _mSails : g != null && g == ambienceGroup ? _mAmb : _mSfx;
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

        // Profile space (x starboard, y up, z forward) → the boat transform's own axes.
        Vector3 Local(Vector3 v) => bowAlongX ? new Vector3(v.z, v.y, -v.x) : v;
        Vector3 At(Vector3 offset) => boat.TransformPoint(Local(offset));
        Vector3 Dir(Vector3 v) => boat.TransformDirection(Local(v));
        // World direction the apparent wind comes from (awa degrees: 0 bow, +90 starboard).
        Vector3 WindFrom(float awa) { float r = awa * Mathf.Deg2Rad; return Dir(new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r))); }

        void Awake()
        {
            if (FoilLabLaunch.DeferWorldForMenu) { enabled = false; return; }
            if (profile == null) { Debug.LogError("SailingAudioController: no profile assigned.", this); enabled = false; return; }
            if (_tel == null) _tel = telemetrySource as IBoatAudioTelemetry;
            if (boat == null) boat = transform;
            _root = boat;
            if (pool == null) { pool = GetComponentInChildren<AudioOneShotPool>(); if (pool == null) pool = gameObject.AddComponent<AudioOneShotPool>(); }

            _default = profile;
            Build();
        }

        // ───────── Per-class profiles: Resources/SailingAudio/{boat id}.asset replaces the default while that class is sailed ─────────
        SailingAudioProfile _default; string _boatId;
        readonly System.Collections.Generic.Dictionary<string, SailingAudioProfile> _byClass = new System.Collections.Generic.Dictionary<string, SailingAudioProfile>();

        SailingAudioProfile ProfileFor(string id)
        {
            if (string.IsNullOrEmpty(id)) return _default;
            if (!_byClass.TryGetValue(id, out var found))
                _byClass[id] = found = Resources.Load<SailingAudioProfile>("SailingAudio/" + id);
            return found != null ? found : _default;
        }

        void UseProfile(SailingAudioProfile next)
        {
            if (next == profile) return;
            Teardown();
            profile = next;
            Build();
            _primed = false;
        }

        void Build()
        {
            var p = profile;
            _idle = new Voice(p.hullIdle, transform, hullGroup);
            AudioClip wake = Fill(p.hullCruise, SailingNoiseClips.Wake), foam = Fill(p.hullPlaning, SailingNoiseClips.Planing);
            _cruise = new Voice(p.hullCruise, transform, hullGroup, wake);              // port side
            _cruiseR = new Voice(p.hullCruise, transform, hullGroup, wake, " R");      // starboard side
            _plane = new Voice(p.hullPlaning, transform, hullGroup, foam);
            _planeR = new Voice(p.hullPlaning, transform, hullGroup, foam, " R");
            _cruiseR.Offset(_cruise); _planeR.Offset(_plane);
            _spray = new Voice(p.spray, transform, hullGroup);
            _vent = new Voice(p.foilVentilation, transform, hullGroup);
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
            _voices = new[] { _cruiseR, _planeR, _spray, _vent, _catCruise, _idle, _cruise, _plane, _ocean, _wLow, _wMid, _wHigh, _luff, _pull, _shore, _rainL, _rainH, _foilFar, _foilPov };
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

        void OnDestroy() => Teardown();

        void Teardown()
        {
            foreach (var clip in _owned) Destroy(clip);
            _owned.Clear(); _bow = _boom = _rig = null;
            if (_voices == null) return;
            foreach (var v in _voices)
                if (v.Src != null) Destroy(v.Src.gameObject);
            _voices = null;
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
            else if (d.BoatId != _boatId) { _boatId = d.BoatId; UseProfile(ProfileFor(_boatId)); }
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
            // ── Mix for the current camera view, eased so a camera cut is not an audio cut ──
            var view = d.CameraView == AudioCameraView.Free ? p.freeMix : d.CameraView == AudioCameraView.Chase ? p.chaseMix : p.helmMix;
            float mixK = 1f - Mathf.Exp(-dt / Mathf.Max(0.02f, p.cameraMixFade));
            _mHull += (view.hull - _mHull) * mixK; _mWind += (view.wind - _mWind) * mixK; _mSails += (view.sails - _mSails) * mixK;
            _mAmb += (view.ambience - _mAmb) * mixK; _mSfx += (view.sfx - _mSfx) * mixK;
            float hullM = master * _mHull, windM = master * _mWind, sailsM = master * _mSails, ambM = master * _mAmb;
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
            // A slam or touchdown pushes the steady water down for a moment so the hit reads, then lets it back up.
            _duckEnv *= Mathf.Exp(-dt / Mathf.Max(0.05f, p.slamDuckRelease));
            float duck = 1f - p.slamDuck * Mathf.Clamp01(_duckEnv), ducked = hullM * duck;
            _idle.Tick(0f, wet * slapMul * slapCam, hPitch, hCut * Mathf.Lerp(.6f, 1f, camCut), ducked, dt);
            // Speed is carried mostly by the filter opening up (and by the wake → foam crossfade), only a little by pitch.
            hPitch *= Mathf.Lerp(p.hullSpeedPitch.x, p.hullSpeedPitch.y, speed01) * (.92f + .08f * immersion);
            hCut *= Mathf.Lerp(p.hullSpeedLowpass.x, p.hullSpeedLowpass.y, speed01) * (.9f + .1f * immersion);
            // One copy per side (equal power: two unrelated copies at 0.707 are as loud as one at 1). Each follows its own
            // hull, so a cat flying a hull loses that side; a source that reports no per-side data plays both evenly.
            float wetMax = Mathf.Max(d.HullWetPort, d.HullWetStbd);
            float port = wetMax > 0.001f ? d.HullWetPort / wetMax : 1f, stbd = wetMax > 0.001f ? d.HullWetStbd / wetMax : 1f;
            float side = listener != null ? Vector3.Dot(Dir(Vector3.right), listener.right) : 1f;
            float hullPan = p.hullStereoWidth * side;
            const float Half = 0.7071f;
            _cruise.SetPan(-hullPan); _cruiseR.SetPan(hullPan); _plane.SetPan(-hullPan); _planeR.SetPan(hullPan);
            _cruise.Tick(speed01, wet * calm * port * Half, hPitch, hCut, ducked, dt);
            _cruiseR.Tick(speed01, wet * calm * stbd * Half, hPitch, hCut, ducked, dt);
            _plane.Tick(speed01, wet * calm * port * Half, hPitch, hCut, ducked, dt);
            _planeR.Tick(speed01, wet * calm * stbd * Half, hPitch, hCut, ducked, dt);
            _spray.Tick(Mathf.Clamp01(d.Spray), d.Capsized ? 0f : camGain, 1f, camCut, hullM, dt);

            // ── Small-cat cruise (displacement, ~1-4 kt): in the water only, mostly audible from the helm ──
            float cruiseKt = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.catCruiseFadeOutStartKt, p.catCruiseFadeOutEndKt, kt));
            float riseKt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, Mathf.Max(0.4f, p.catCruiseFullKt), kt));
            float catOn = d.SmallCat && !d.Capsized ? riseKt * cruiseKt * Mathf.Lerp(1f, p.airborneHullKeep, Mathf.Clamp01(d.Airborne)) : 0f;
            float catPitch = Mathf.Lerp(p.catCruisePitch.x, p.catCruisePitch.y, Mathf.InverseLerp(1f, p.catCruiseTopKt, kt));
            float catSpeed = Mathf.Lerp(.5f, 1.15f, Mathf.InverseLerp(1f, p.catCruiseTopKt, kt));   // a little louder as it speeds up
            _catCruise.Tick(0f, catOn * camGain * catSpeed, catPitch, camCut, hullM, dt);

            // ── Foil flight: chase recording vs POV recording, crossfaded by camera; only while the hulls are clear ──
            float lift01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.foilLiftStart, p.foilLiftFull, d.FoilLift));
            float flight01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, d.Airborne));
            float foilTarget = d.FoilCraft && !d.Capsized ? Mathf.Max(lift01, flight01) * (1f - Mathf.Clamp01(d.FoilBreach)) : 0f;
            // Quick to start (no dead lead-in), slow to leave (a ventilating foil trails off, it doesn't cut).
            float foilTau = foilTarget > _foilGate ? p.foilAttackSeconds : p.foilReleaseSeconds;
            _foilGate += (foilTarget - _foilGate) * (1f - Mathf.Exp(-dt / Mathf.Max(0.01f, foilTau)));
            float foilOn = _foilGate;
            _povMix = Mathf.SmoothDamp(_povMix, d.PovCamera ? 1f : 0f, ref _povMixV, Mathf.Max(0.05f, p.foilCameraFade), Mathf.Infinity, dt);
            _foilFar.Tick(speed01, foilOn * (1f - _povMix), 1f, 1f, hullM, dt);
            _foilPov.Tick(speed01, foilOn * _povMix, 1f, 1f, hullM, dt);
            // Ventilation: the opposite gate to the foil loops (they fade out as the foil breaches, this fades in).
            float ventOn = d.FoilCraft && !d.Capsized ? Mathf.Max(lift01, flight01) : 0f;
            _vent.Tick(Mathf.Clamp01(d.FoilBreach), ventOn, 1f, 1f, hullM, dt);

            // ── Ocean bed ──
            _ocean.Tick(sea01, calm, 1f, 1f, ambM * duck, dt);

            // ── Wind (apparent) ──
            float wCut = Mathf.Clamp01(p.windAngleLowpass.Evaluate(awaAbs01));
            _wLow.Tick(aws01, 1f, 1f, wCut * .76f, windM, dt);
            _wMid.Tick(aws01, 1f, .9f + .2f * aws01, wCut * .71f, windM, dt);
            _wHigh.Tick(aws01, Mathf.Max(0f, p.windAngleWhistle.Evaluate(awaAbs01)), 1f, wCut, windM, dt);
            UpdateWindPan(d.ApparentWindAngle, dt);

            // ── Shoreline + rain ──
            float shore01 = Mathf.Clamp01(d.ShoreProximity), rain01 = Mathf.Clamp01(d.Rain);
            _shore.Tick(shore01, 1f, 1f, 1f, ambM, dt);
            _rainL.Tick(rain01, 1f, 1f, 1f, ambM, dt);
            _rainH.Tick(rain01, 1f, 1f, 1f, ambM, dt);

            // ── Sail luff ──
            _luff.Tick(luff01, Mathf.Clamp01(p.luffWindGate.Evaluate(aws01)), 1f, 1f, sailsM, dt);

            // Pulley: a seamless rope/ratchet loop that follows the haul. Restart it from the top each time it has faded out.
            if (live && !_primed) { Prime(d); _primed = true; }
            if (live) DetectSailSnap(d, p, now, aws01, luff01, speed01);
            bool pulling = live && !d.Capsized && ((d.SheetingIn && d.SmallCat) || now < _sheetUntil);
            if (pulling && !_hauling && _pull.Src.volume < 0.01f && _pull.Src.clip != null) _pull.Src.timeSamples = 0;
            _hauling = pulling;
            _pull.Tick(pulling ? 1f : 0f, .56f, 1f + .12f * Mathf.Clamp01(d.SwingRate), .85f, sailsM, dt);

            // ── One-shots ──
            if (!live) return;

            if (p.waveImpacts) DetectImpact(d, p, now, wet, Mathf.Min(1f, dGain));
            if (d.Touchdown && p.touchdown.HasClips) _duckEnv = Mathf.Max(_duckEnv, d.TouchdownSpeed / Mathf.Max(0.1f, p.touchdownFullSpeed));
            if (d.Touchdown) Fire(p.touchdown, At(p.bowOffset), d.TouchdownSpeed / Mathf.Max(0.1f, p.touchdownFullSpeed), sfxGroup, 1f, _impactCam);
            if (d.Takeoff) Fire(p.takeoff, boat.position, Mathf.Clamp01(speed01 * 2f), sfxGroup, 1f, _impactCam);
            if (d.CapsizeStart) Fire(p.capsizeSplash, boat.position, 1f, sfxGroup, 1f, _impactCam);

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
            Fire(profile.spinnakerUnfurl, At(profile.sailOffset), 1f, sailsGroup);
        }

        void Prime(in BoatAudioData d)
        {
            _minVy = d.VerticalVelocity; _prevRudder = d.RudderInput; _awsSlow = d.ApparentWindSpeed;
            _side = BoomSide(d.BoomAngle);
            _lastSlam = d.Slam; _loadSlow = d.RigLoad; _duckEnv = 0f;
            _gybe = d.GybeSlam;
            _swing = d.Maneuver != 0;
            _flipPending = false;
            _sheetUntil = 0;
            _creakT = Random.Range(0.5f, 2f);
        }

        // Wind direction relative to the CAMERA: how far the wind's source lies to the camera's right (+1) or left (-1).
        void UpdateWindPan(float awa, float dt)
        {
            var p = profile;
            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            Vector3 from = WindFrom(awa); from.y = 0f;
            Vector3 right = listener != null ? listener.right : Dir(Vector3.right); right.y = 0f;
            float target = from.sqrMagnitude > 1e-6f && right.sqrMagnitude > 1e-6f ? Vector3.Dot(from.normalized, right.normalized) * p.windPanAmount : 0f;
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
                pool.Play(_bow, At(p.bowOffset), (.15f + .54f * force) * wet * _impactCam * _mSfx, Random.Range(.88f, 1.1f), sfxGroup, .52f);
            else
            {
                Fire(set, At(p.bowOffset), p.impactVolume.Evaluate(force) * distGain * _impactCam, sfxGroup);
                _duckEnv = Mathf.Max(_duckEnv, force);
            }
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
                pool.Play(_boom, At(p.cockpitOffset), (.19f + .35f * aws01) * (_flipJibe ? 1 : .7f) * _mSails,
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
                At(p.sailOffset), fill, sailsGroup, .92f + .16f * fill, p.sailFillGain);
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
            // Real creak clips only: the rig also talks when the sail load itself jumps (sheeting on, bearing away, a puff).
            _loadSlow = Mathf.Lerp(_loadSlow, d.RigLoad, 1f - Mathf.Exp(-dt / 1.5f));
            if (p.creak.HasClips)
                s = Mathf.Max(s, Mathf.InverseLerp(p.creakLoadDelta * .5f, p.creakLoadDelta * 2f, Mathf.Abs(d.RigLoad - _loadSlow)) * Mathf.Clamp01(d.RigLoad));
            _creakT -= dt;
            if (s < 0.05f || _creakT > 0f || d.Capsized) return;
            _creakT = 4f + Mathf.Lerp(p.creakInterval.y, p.creakInterval.x, s) * Random.Range(0.7f, 1.3f);
            Vector3 at = At(new Vector3(Random.Range(-1f, 1f), 0.5f, Random.Range(-2f, 2f)));
            if (p.creak.HasClips) Fire(p.creak, at, s, sfxGroup);
            else pool.Play(_rig, at, (.08f + .24f * s) * _mSfx, Random.Range(.83f, 1.1f), sfxGroup, .45f);
        }

        // ───────── Winch ratchet (hauling), rope run (easing), tighten (stop hauling), tiller movement ─────────
        void UpdateControls(in BoatAudioData d, SailingAudioProfile p, float now, float dt, float speed01)
        {
            Vector3 at = At(p.cockpitOffset);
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
                Fire(p.tillerMove, At(p.cockpitOffset + new Vector3(0f, 0f, -0.8f)), Mathf.Clamp01(rate / (p.tillerRate * 3f)), sfxGroup);
            }
        }

        // ───────── Spatialised breaking crests around the boat ─────────
        void UpdateCrests(in BoatAudioData d, SailingAudioProfile p, float dt, float sea01)
        {
            _crestT -= dt;
            if (sea01 < 0.03f || _crestT > 0f || !p.waveCrest.HasClips) return;
            _crestT = Mathf.Max(0.2f, p.crestInterval.Evaluate(sea01)) * Random.Range(0.6f, 1.4f);

            Vector3 dir;   // horizontal, from the boat towards the crest
            Vector3 wind = WindFrom(d.ApparentWindAngle); wind.y = 0f;
            if (Random.value < p.crestWindwardBias && wind.sqrMagnitude > 1e-6f) dir = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * wind.normalized;
            else dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            float r = Random.Range(p.crestRadius.x, p.crestRadius.y);
            Fire(p.waveCrest, boat.position + dir * r, Mathf.Lerp(0.3f, 1f, sea01) * Random.Range(0.6f, 1f), ambienceGroup);
        }

        // Scales between the set's volume range by intensity (0..1), randomises pitch (× pitchMul), plays via the pool.
        void Fire(OneShotSet set, Vector3 pos, float intensity, AudioMixerGroup group, float pitchMul = 1f, float gain = 1f)
        {
            if (set == null || !set.HasClips) return;
            float v = Mathf.Min(1f, Mathf.Lerp(set.volume.x, set.volume.y, Mathf.Clamp01(intensity)) * gain * Mix(group));
            float pt = Random.Range(set.pitch.x, set.pitch.y) * pitchMul;
            pool.Play(set.Pick(), pos, v, pt, group, set.spatialBlend, set.minDistance, set.maxDistance);
        }
    }
}
