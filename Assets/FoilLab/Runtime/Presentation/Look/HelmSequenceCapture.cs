// HelmSequenceCapture.cs — a scripted, repeatable Hobie 16 sailing run that records the helm view and four boat-local views (bow contact, wake
// astern, side, overhead) plus a per-step telemetry CSV, for matched custom-water / F12 HDRP-water comparisons.
//   Start (Play mode, boat sailing in a normal venue): HelmSequenceCapture.Begin("tag", tws, sea01, hdrpWater)
// The run is a pure function of sim time: Time.captureFramerate fixes the frame step, the wind seed is fixed, and the helm follows the schedule
// in Script (target true wind angle + power, with tacks). Output: Shots/HelmSequence/<tag>/helm_#####.jpg (1280x720, no HUD: rendered from the
// camera, not the screen), quad_#####.jpg (2x2 of 640x360), telemetry.csv, meta.txt. Frames are numbered by render frame, every Every-th one.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(500)]   // after CameraRig and every view has posed this frame
    public sealed class HelmSequenceCapture : MonoBehaviour
    {
        public static HelmSequenceCapture Instance { get; private set; }
        public static bool Running => Instance != null;

        struct Seg { public float end; public float twa, power; public string label; public bool tackAtStart; }
        // sim seconds since the run started; targets are true wind angles (deg), power 0..1 (1 = sheets fully trimmed)
        static readonly Seg[] Script =
        {
            new Seg { end = 16, twa = 55, power = 0.9f, label = "close-hauled, build speed" },
            new Seg { end = 40, twa = 90, power = 1.0f, label = "bear away to a beam reach: lift off" },
            new Seg { end = 60, twa = 100, power = 1.0f, label = "hold the reach through the chop" },
            new Seg { end = 78, twa = 140, power = 0.8f, label = "bear away hard: the turn, the old wake stays behind" },
            new Seg { end = 94, twa = 100, power = 1.0f, label = "head back up to the reach" },
            new Seg { end = 112, twa = 95, power = 0.0f, label = "sheets out, coast down" },
        };
        public static float Duration => Script[Script.Length - 1].end;

        const int W = 640, H = 360, HelmW = 1280, HelmH = 720;
        public int Every = 5;
        float _hour = 14f; int _tack = 1; string _tag, _dir; SimRunner _runner; Camera _cam; ManualHelm _helm;
        RenderTexture _rt, _rtHelm; Texture2D _quad, _helmTex; StringBuilder _csv = new StringBuilder(); float _t0; bool _t0Set; int _frame, _seg = -1, _every;
        float _tws, _sea; bool _hdrp; double _lastLogT = -1;
        readonly List<string> _events = new List<string>();

        public struct Job { public string tag; public float tws, sea01; public bool hdrp; public int tack; public float hour; }
        static readonly Queue<Job> Pending = new Queue<Job>();

        /// <summary>Run these jobs back to back (each rebuilds the boat on its tack from the venue start, so every run starts identically).</summary>
        public static void RunQueue(IEnumerable<Job> jobs, int every = 10)
        {
            Pending.Clear(); foreach (var j in jobs) Pending.Enqueue(j);
            if (Instance != null) Destroy(Instance.gameObject);
            Next(every);
        }
        static void Next(int every)
        {
            if (Pending.Count == 0) return;
            var j = Pending.Dequeue();
            Begin(j.tag, j.tws, j.sea01, j.hdrp, every, j.tack, j.hour);
        }

        public static HelmSequenceCapture Begin(string tag, float tws, float sea01, bool hdrpWater, int every = 5, int tack = 1, float hour = 0f)
        {
            if (Instance != null) Destroy(Instance.gameObject);
            var go = new GameObject("HelmSequenceCapture");
            var c = go.AddComponent<HelmSequenceCapture>();
            c._tag = tag; c._tws = tws; c._sea = sea01; c._hdrp = hdrpWater; c.Every = Mathf.Max(1, every); c._tack = tack < 0 ? -1 : 1; c._hour = hour > 0 ? hour : 14f;
            return c;
        }

        void Awake() { Instance = this; }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ManualHelm.ScriptedSteer = ManualHelm.ScriptedPower = float.NaN;
            Time.captureFramerate = 0;
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            if (_rtHelm != null) { _rtHelm.Release(); Destroy(_rtHelm); }
            if (_quad != null) Destroy(_quad);
            if (_helmTex != null) Destroy(_helmTex);
        }

        void Start()
        {
            _runner = FindFirstObjectByType<SimRunner>(); _cam = Camera.main; _helm = FindFirstObjectByType<ManualHelm>();
            _dir = Path.Combine("Shots", "HelmSequence", _tag); Directory.CreateDirectory(_dir);
            foreach (var f in Directory.GetFiles(_dir)) File.Delete(f);   // a re-run replaces its own tag only
            var ld = LookDevMode.Instance;   // Test Mode: the sandbox's own small water patch, no venue to load
            if (ld != null) { ld.FreeSail = true; ld.SetMode(LookDevMode.CamMode.Helm); }
            _runner.Build(null, null, null, _tack);   // the same start every run, on the chosen tack
            var c = _runner.Settings.controls;
            if (ld == null) c.Tws = _tws; c.WindSeed = 12345; c.Gust = 0; c.Shift = 0;
            _runner.Sim.SetControls(new ControlPatch { Tws = c.Tws, WindSeed = 12345, Gust = 0, Shift = 0 });
            if (ld != null) { ld.CaptureSetup(_hour, _sea, false); ld.SetMode(LookDevMode.CamMode.Helm); _tws = (float)_runner.Sim.Ctl.Tws; }   // Test Mode: slider = wind + sea, clock held at the chosen hour
            var w = ld != null ? null : _runner.Waves;
            if (w != null) { float m = _sea < 0.5f ? Mathf.Lerp(0.04f, 0.6f, _sea * 2f) : Mathf.Lerp(0.6f, 1.5f, (_sea - 0.5f) * 2f); w.SetAmpScale(m / 0.6f); w.SetMode(m > 1.2f ? WaveMode.Chop : WaveMode.Calm); }
            var rig = FindFirstObjectByType<CameraRig>(); if (rig != null) { rig.enabled = true; rig.Choose(CameraRig.Preset.Fpv); }   // the helm frame is first person
            Time.captureFramerate = 30;
            _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); _rt.Create();
            _rtHelm = new RenderTexture(HelmW, HelmH, 24, RenderTextureFormat.ARGB32); _rtHelm.Create();
            _quad = new Texture2D(W * 2, H * 2, TextureFormat.RGB24, false); _helmTex = new Texture2D(HelmW, HelmH, TextureFormat.RGB24, false);
            _csv.AppendLine("T,kt,twa,tack,heel_deg,pitch_deg,ride_m,flight,wet_hull0,wet_hull1,wetted_len_m,bow_imm_m,stern_imm_m,slam,bow_vert_ms,rudder_deg,crew_mode,segment");
            _runner.Stepped += OnStep;
        }

        void OnStep(SimOutput o)
        {
            if (!_t0Set) { _t0 = (float)o.T; _t0Set = true; }
            float t = (float)o.T - _t0;
            int si = 0; while (si < Script.Length - 1 && t >= Script[si].end) si++;
            if (si != _seg)
            {
                _seg = si; var s = Script[si];
                _events.Add($"{t:0.0}s  {s.label}  (target TWA {s.twa}, power {s.power})");
                if (s.tackAtStart) { var sim = _runner.Sim; sim.SetTackSide(-sim.St.TackSide); _events.Add($"{t:0.0}s  tack -> side {sim.St.TackSide}"); }
            }
            var seg = Script[_seg];
            double err = seg.twa - o.TwaTrue; int side = _runner.Sim.St.TackSide < 0 ? -1 : 1;
            ManualHelm.ScriptedSteer = (float)Mathf.Clamp((float)(err * 0.08), -1f, 1f) * SteerSign * side;
            ManualHelm.ScriptedPower = seg.power;
            _csv.Append(t.ToString("0.000", CultureInfo.InvariantCulture)).Append(',').Append(o.SpeedKt.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(o.TwaTrue.ToString("0.0", CultureInfo.InvariantCulture))
                .Append(',').Append(_runner.Sim.St.TackSide).Append(',').Append((-o.Roll * o.CrewSide * SimMath.R2D).ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append((o.Pitch * SimMath.R2D).ToString("0.0", CultureInfo.InvariantCulture))
                .Append(',').Append(o.Ride.ToString("0.000", CultureInfo.InvariantCulture)).Append(',').Append(o.Flight.ToString("0.00", CultureInfo.InvariantCulture))
                .Append(',').Append(o.WetSide[0].ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(o.WetSide[1].ToString("0.00", CultureInfo.InvariantCulture))
                .Append(',').Append(o.HullWettedLength.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(o.BowImmersion.ToString("0.000", CultureInfo.InvariantCulture)).Append(',').Append(o.SternImmersion.ToString("0.000", CultureInfo.InvariantCulture))
                .Append(',').Append(o.SlamIntensity.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(o.BowVerticalEntrySpeed.ToString("0.00", CultureInfo.InvariantCulture))
                .Append(',').Append(o.RudderDeg.ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append((int)o.CrewMode).Append(',').Append(_seg).AppendLine();
        }

        /// <summary>+1 or -1: which way the scripted steer value turns toward a larger true wind angle. Set by the first calibration run.</summary>
        public static float SteerSign = 1f;

        /// <summary>Which views a run records: -1 = helm + the 2x2 of four boat views; 0 = helm only; 1..4 = that one boat view only (bow contact, wake astern, side, overhead), as view#_#####.jpg.</summary>
        public static int View = -1;

        void LateUpdate()
        {
            if (!_t0Set || _cam == null) return;
            float t = (float)_runner.Sim.Out.T - _t0;
            if (t >= Duration) { Finish(); return; }
            if ((_frame++ % Every) != 0) return;
            _runner.GetInterpolatedPose(out var bp, out var br);
            var yaw = Quaternion.Euler(0f, br.eulerAngles.y, 0f);
            float L = (float)_runner.Sim.Boat.Hull.Length;
            var (p0, r0, f0, n0) = (_cam.transform.position, _cam.transform.rotation, _cam.fieldOfView, _cam.nearClipPlane);
            var prev = _cam.targetTexture;
            if (View > 0)
            {   // one boat-local view alone, at the helm frame's size
                var (e, a, fov) = LookDevMode.QuadView(View - 1, L);
                var we = bp + yaw * new Vector3(e.x, e.y, -e.z); var wa = bp + yaw * new Vector3(a.x, a.y, -a.z);
                if (we.y < 0.12f) we.y = 0.12f;
                _cam.nearClipPlane = 0.05f; _cam.transform.SetPositionAndRotation(we, Quaternion.LookRotation(wa - we, Vector3.up)); _cam.fieldOfView = fov;
                RenderTo(_rtHelm, _helmTex, 0, 0); File.WriteAllBytes(Path.Combine(_dir, $"view{View}_{_frame - 1:00000}.jpg"), _helmTex.EncodeToJPG(88));
                _cam.transform.SetPositionAndRotation(p0, r0); _cam.fieldOfView = f0; _cam.nearClipPlane = n0; _cam.targetTexture = prev;
                return;
            }
            // helm: the camera exactly as the game has it
            RenderTo(_rtHelm, _helmTex, 0, 0); File.WriteAllBytes(Path.Combine(_dir, $"helm_{_frame - 1:00000}.jpg"), _helmTex.EncodeToJPG(88));
            if (View == 0) { _cam.targetTexture = prev; return; }
            _cam.nearClipPlane = 0.05f;
            for (int i = 0; i < 4; i++)
            {
                var (e, a, fov) = LookDevMode.QuadView(i, L);
                var we = bp + yaw * new Vector3(e.x, e.y, -e.z); var wa = bp + yaw * new Vector3(a.x, a.y, -a.z);
                if (we.y < 0.12f) we.y = 0.12f;
                _cam.transform.SetPositionAndRotation(we, Quaternion.LookRotation(wa - we, Vector3.up)); _cam.fieldOfView = fov;
                RenderTo(_rt, _quad, (i & 1) * W, (1 - (i >> 1)) * H);   // texture y is bottom-up: panels 0,1 on top
            }
            File.WriteAllBytes(Path.Combine(_dir, $"quad_{_frame - 1:00000}.jpg"), _quad.EncodeToJPG(88));
            _cam.transform.SetPositionAndRotation(p0, r0); _cam.fieldOfView = f0; _cam.nearClipPlane = n0; _cam.targetTexture = prev;
        }

        void RenderTo(RenderTexture rt, Texture2D dst, int x, int y)
        {
            _cam.targetTexture = rt; _cam.Render(); _cam.targetTexture = null;
            var old = RenderTexture.active; RenderTexture.active = rt;
            dst.ReadPixels(new Rect(0, 0, rt.width, rt.height), x, y); dst.Apply(false);
            RenderTexture.active = old;
        }

        void Finish()
        {
            _runner.Stepped -= OnStep;
            File.WriteAllText(Path.Combine(_dir, "telemetry.csv"), _csv.ToString());
            var m = new StringBuilder();
            var c = _runner.Settings.controls;
            m.AppendLine($"tag {_tag}").AppendLine($"water pass: custom").AppendLine($"start tack {_tack}  boat {_runner.Sim.Boat.Id}  venue {FoilLabLaunch.Lake}  gfx {FoilLabLaunch.Gfx}  quality level {QualitySettings.GetQualityLevel()}")
                .AppendLine($"local hour {_hour}  TWS {_runner.Sim.Ctl.Tws:0.0} kt  sea slider {_sea}  wind seed {c.WindSeed}  gust {c.Gust}  fixed dt {Time.fixedDeltaTime}  captureFramerate 30  every {Every} frames  steerSign {SteerSign}")
                .AppendLine($"helm camera fov {f0(_cam)}  exposure: see volume  frames {_frame}").AppendLine("schedule:");
            foreach (var e in _events) m.AppendLine("  " + e);
            File.WriteAllText(Path.Combine(_dir, "meta.txt"), m.ToString());
            Debug.Log($"HelmSequenceCapture: {_tag} done, {_frame} frames -> {_dir}");
            int ev = Every; Destroy(gameObject); Next(ev);
        }
        static float f0(Camera c) => c.fieldOfView;
    }
}
