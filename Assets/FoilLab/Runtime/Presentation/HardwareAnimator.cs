// HardwareAnimator.cs — the deck hardware you press E on, animated from the sim's own continuous state (DeckLayout stations):
// the jib furler drum (turns with Out.JibFurl, ~8 turns furled to unfurled), the steering wheel (lock to lock from the rudder
// angle) or a tiller bar (swings with the rudder), winch drums (spin as the sheet value moves, by hand or by the trimmers), and
// the cockpit pods (autopilot, foil cant, ride height, furler, auto-trim: a button that travels a few mm when its state flips and
// an emissive LED, green / amber / cyan / off). Everything is built once per boat (Runtime Rebuilt) and posed in boat-local space
// under a root that follows the runner's interpolated pose, so it stays rock-solid while heeling and foiling. LateUpdate only
// writes cached transforms and, when a LED changes colour, a reused MaterialPropertyBlock: no allocations, no GetComponent.
// The Hobie's own tiller bar, jib sheet and traveller car are BoatRigView's (sail-driven); this adds what it lacks.
// Audio can read FurlFraction / FurlRate / WinchRate / CantRate / WheelRate or subscribe to StateChanged without any coupling back.
using System;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class HardwareAnimator : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] Shader boatShader;
        [Tooltip("Furler drum turns from unfurled to fully furled.")] [SerializeField] float furlerTurns = 8f;
        [Tooltip("Steering wheel turns lock to lock (each way is half).")] [SerializeField] float wheelTurnsLockToLock = 3f;
        [Tooltip("Winch drum degrees per sheet unit (0–100).")] [SerializeField] float winchDegPerUnit = 18f;
        [Tooltip("Button travel, m, and how long its press lasts, s.")] [SerializeField] Vector2 buttonTravel = new Vector2(0.004f, 0.18f);

        // ---- zero-GC hooks for audio / haptics (read in any Update; no events allocate) ----
        /// <summary>0 = jib fully unfurled, 1 = fully furled.</summary>
        public float FurlFraction { get; private set; }
        /// <summary>Furl change, fraction per second (signed; + = furling).</summary>
        public float FurlRate { get; private set; }
        /// <summary>Sheet trim speed on the faster winch, −1..1 (+ = hauling in).</summary>
        public float WinchRate { get; private set; }
        /// <summary>Largest foil cant speed of the two boards, 0..1 per second (hydraulic whir).</summary>
        public float CantRate { get; private set; }
        /// <summary>Wheel / tiller angular speed, turns per second (signed).</summary>
        public float WheelRate { get; private set; }
        /// <summary>A cockpit button changed state (its station kind and the new state code).</summary>
        public event Action<DeckStationKind, int> StateChanged;

        enum Part { Wheel, Tiller, Furler, Winch, Pod }

        struct Item
        {
            public Part Part; public DeckStationKind Kind; public int Sheet;   // Sheet: 0 main, 1 jib
            public Transform Spin, Button; public Vector3 ButtonRest;
            public MeshRenderer Led; public int State; public float Press, Angle;
            public float PrevSheet; public bool Init;
        }

        Transform _root; Item[] _items = new Item[0]; int _n;
        Mesh _torus; Material _matMetal, _matDark, _matLed; MaterialPropertyBlock _mpb; ManualHelm _helm;
        string _classId; bool _hobie; float _prevFurl = -1, _prevCant0, _prevCant1; bool _cantInit; float _prevRud; bool _rudInit;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor"), BaseId = Shader.PropertyToID("_BaseColor");

        static readonly Color Off = new Color(0.02f, 0.02f, 0.02f), Green = new Color(0.1f, 1f, 0.25f), Amber = new Color(1f, 0.55f, 0.05f), Cyan = new Color(0.1f, 0.7f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAttach()
        {
            if (FoilLabLaunch.DeferWorldForMenu) return;
            var r = FindFirstObjectByType<SimRunner>();
            if (r != null && r.GetComponent<HardwareAnimator>() == null) r.gameObject.AddComponent<HardwareAnimator>();
        }

        void Awake() { if (runner == null) runner = GetComponent<SimRunner>(); }
        void OnEnable() { if (runner != null) runner.Rebuilt += Rebuild; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Rebuild; }
        void Start() { Rebuild(); }

        void OnDestroy()
        {
            Clear();
            foreach (UnityEngine.Object o in new UnityEngine.Object[] { _torus, _matMetal, _matDark, _matLed }) if (o != null) Destroy(o);
        }

        void Clear()
        {
            if (_root != null) Destroy(_root.gameObject);
            _root = null; _n = 0;
        }

        // ------------------------------------------------------------------ build (once per boat)

        /// <summary>Rebuild the deck hardware now (a glb that draws its own tiller / furler drum just loaded).</summary>
        public void RebuildNow() { if (isActiveAndEnabled) Rebuild(); }

        void Rebuild()
        {
            Clear();
            if (runner == null || runner.Sim == null || FoilLabLaunch.DeferWorldForMenu) return;
            var boat = runner.Sim.Boat;
            _classId = boat.Id;
            _hobie = boat.Id == "hobie";
            var L = DeckLayouts.For(boat);
            if (L == null || L.Stations.Count == 0) return;
            if (_helm == null) _helm = FindFirstObjectByType<ManualHelm>();
            if (_matMetal == null)
            {
                var sh = boatShader != null ? boatShader : Shader.Find("FoilLab/BoatLit");
                _matMetal = Mat(sh, new Color(0.62f, 0.64f, 0.68f), 0.28f, 0.9f);
                _matDark = Mat(sh, new Color(0.05f, 0.05f, 0.06f), 0.55f, 0.1f);
                _matLed = Mat(sh, new Color(0.02f, 0.02f, 0.02f), 0.3f, 0f);
                _mpb = new MaterialPropertyBlock();
                _torus = Torus(0.19f, 0.013f, 28, 8);
            }
            _root = new GameObject("BoatHardware").transform; _root.SetParent(transform, false);
            if (_items.Length < L.Stations.Count) _items = new Item[L.Stations.Count];
            for (int i = 0; i < L.Stations.Count; i++) BuildStation(L.Stations[i]);
            _prevFurl = -1; _cantInit = false; _rudInit = false;
        }

        static Material Mat(Shader sh, Color c, float rough, float metal)
        {
            var m = new Material(sh) { name = "hardware" };
            m.SetVector(BaseId, new Vector4(c.r, c.g, c.b, 1)); m.SetFloat("_Roughness", rough); m.SetFloat("_Metalness", metal); m.SetFloat("_EnvIntensity", 1f);
            return m;
        }

        Transform Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(t); go.name = name;
            var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = SmallPartShadows.For(go.GetComponent<MeshFilter>().sharedMesh, go.transform);
            return go.transform;
        }

        Transform Node(string name, Transform parent, Vector3 pos)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.localPosition = pos; return t;
        }

        void BuildStation(DeckStation s)
        {
            // sim frame (+x bow, +y up, +z starboard) → Unity (z mirrored)
            float floor = (float)(s.Y - s.Height);
            var at = new Vector3((float)s.X, floor, -(float)s.Z);
            ref var it = ref _items[_n]; it = default; it.Kind = s.Kind; it.State = int.MinValue;
            switch (s.Kind)
            {
                case DeckStationKind.Helm:
                    if (s.Label == "Tiller") { if (_hobie || GlbHardwareDriver.Owns(_classId, "Tiller")) return; BuildTiller(ref it, at, (float)s.Y); }
                    else BuildWheel(ref it, at, floor);
                    break;
                case DeckStationKind.JibFurl: BuildFurler(ref it, at, floor); break;
                case DeckStationKind.MainSheet: case DeckStationKind.JibSheet:
                    it.Sheet = s.Kind == DeckStationKind.MainSheet ? 0 : 1; BuildWinch(ref it, at, floor); break;
                default: BuildPod(ref it, at, floor, (float)s.Height); break;
            }
            _n++;
        }

        void BuildWheel(ref Item it, Vector3 at, float floor)
        {
            it.Part = Part.Wheel;
            float h = 0.95f;
            var pedestal = Node("wheelPedestal", _root, at);
            Prim(PrimitiveType.Cylinder, "post", pedestal, new Vector3(0, h * 0.5f - 0.1f, 0), new Vector3(0.06f, h * 0.5f - 0.1f, 0.06f), _matMetal);
            var pivot = Node("wheelPivot", pedestal, new Vector3(0, h, 0));
            const float tilt = 25f * Mathf.Deg2Rad;   // the dish faces aft and up, toward the helmsman
            pivot.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Cos(tilt), Mathf.Sin(tilt), 0f), Vector3.up);
            var spin = Node("wheel", pivot, Vector3.zero);
            var rimGo = new GameObject("rim"); rimGo.transform.SetParent(spin, false);
            rimGo.AddComponent<MeshFilter>().sharedMesh = _torus; rimGo.AddComponent<MeshRenderer>().sharedMaterial = _matDark;
            for (int k = 0; k < 3; k++)
            {
                var sp = Prim(PrimitiveType.Cube, "spoke", spin, Vector3.zero, new Vector3(0.38f, 0.016f, 0.016f), _matMetal);
                sp.localRotation = Quaternion.AngleAxis(k * 60f, Vector3.forward);
            }
            Prim(PrimitiveType.Sphere, "hub", spin, Vector3.zero, new Vector3(0.07f, 0.07f, 0.05f), _matMetal);
            Prim(PrimitiveType.Sphere, "knob", spin, new Vector3(0.19f, 0, 0), new Vector3(0.03f, 0.03f, 0.03f), _matMetal);   // the turning knob at the top when centred
            it.Spin = spin;
        }

        void BuildTiller(ref Item it, Vector3 at, float y)
        {
            it.Part = Part.Tiller;
            // hinge at the stock (aft of the helm); the bar and extension reach forward to the helmsman
            var pivot = Node("tillerPivot", _root, new Vector3(at.x - 0.9f, y, at.z));
            Prim(PrimitiveType.Cylinder, "bar", pivot, new Vector3(0.5f, 0, 0), new Vector3(0.025f, 0.55f, 0.025f), _matDark).localRotation = Quaternion.AngleAxis(90f, Vector3.forward);
            Prim(PrimitiveType.Sphere, "knob", pivot, new Vector3(1.05f, 0, 0), new Vector3(0.04f, 0.04f, 0.04f), _matMetal);
            it.Spin = pivot;
        }

        void BuildFurler(ref Item it, Vector3 at, float floor)
        {
            it.Part = Part.Furler;
            var body = Node("furler", _root, at + new Vector3(0, 0.1f, 0));
            if (GlbHardwareDriver.Owns(_classId, "Furler_Drum"))
            {   // the glb draws and spins its own drum: keep only the state LED and an (invisible) spin node
                it.Spin = Node("drum", body, Vector3.zero); MakeLed(ref it, body, new Vector3(0.09f, 0.02f, 0f));
                return;
            }
            Prim(PrimitiveType.Cylinder, "base", body, new Vector3(0, -0.06f, 0), new Vector3(0.1f, 0.03f, 0.1f), _matMetal);
            var drum = Node("drum", body, Vector3.zero);
            Prim(PrimitiveType.Cylinder, "drumBody", drum, Vector3.zero, new Vector3(0.12f, 0.045f, 0.12f), _matDark);
            for (int k = 0; k < 4; k++)   // flanges and a pin make the spin visible
                Prim(PrimitiveType.Cube, "rib", drum, new Vector3(0.06f * Mathf.Cos(k * 1.5708f), 0, 0.06f * Mathf.Sin(k * 1.5708f)), new Vector3(0.012f, 0.05f, 0.012f), _matMetal);
            Prim(PrimitiveType.Cylinder, "flange", body, new Vector3(0, 0.05f, 0), new Vector3(0.15f, 0.004f, 0.15f), _matMetal);
            it.Spin = drum; MakeLed(ref it, body, new Vector3(0.09f, 0.02f, 0f));
        }

        void BuildWinch(ref Item it, Vector3 at, float floor)
        {
            it.Part = Part.Winch;
            Prim(PrimitiveType.Cylinder, "winchBase", _root, at + new Vector3(0, 0.04f, 0), new Vector3(0.12f, 0.04f, 0.12f), _matMetal);
            var drum = Node("winchDrum", _root, at + new Vector3(0, 0.15f, 0));
            Prim(PrimitiveType.Cylinder, "drum", drum, Vector3.zero, new Vector3(0.09f, 0.07f, 0.09f), _matMetal);
            for (int k = 0; k < 3; k++)
                Prim(PrimitiveType.Cube, "groove", drum, new Vector3(0, -0.04f + k * 0.04f, 0), new Vector3(0.095f, 0.008f, 0.095f), _matDark);
            Prim(PrimitiveType.Cylinder, "top", drum, new Vector3(0, 0.075f, 0), new Vector3(0.07f, 0.008f, 0.07f), _matDark);
            Prim(PrimitiveType.Cube, "handleSocket", drum, new Vector3(0.035f, 0.085f, 0), new Vector3(0.03f, 0.016f, 0.016f), _matMetal);   // shows the rotation
            it.Spin = drum; MakeLed(ref it, _root, at + new Vector3(0.1f, 0.03f, 0));
        }

        void BuildPod(ref Item it, Vector3 at, float floor, float height)
        {
            it.Part = Part.Pod;
            float top = height - 0.2f;   // a console a little under the interaction sphere's centre
            Prim(PrimitiveType.Cylinder, "podPost", _root, at + new Vector3(0, top * 0.5f, 0), new Vector3(0.05f, top * 0.5f, 0.05f), _matDark);
            var head = Node("podHead", _root, at + new Vector3(0, top, 0));
            Prim(PrimitiveType.Cube, "panel", head, Vector3.zero, new Vector3(0.14f, 0.04f, 0.1f), _matDark);
            var btn = Prim(PrimitiveType.Cylinder, "button", head, new Vector3(0, 0.024f, 0), new Vector3(0.05f, 0.008f, 0.05f), _matMetal);
            it.Button = btn; it.ButtonRest = btn.localPosition;
            MakeLed(ref it, head, new Vector3(0.05f, 0.024f, 0.03f));
        }

        void MakeLed(ref Item it, Transform parent, Vector3 pos)
        {
            var led = Prim(PrimitiveType.Sphere, "led", parent, pos, new Vector3(0.016f, 0.016f, 0.016f), _matLed);
            it.Led = led.GetComponent<MeshRenderer>(); it.Led.shadowCastingMode = ShadowCastingMode.Off;
            SetLed(it.Led, Off);
        }

        /// <summary>A torus in the local XY plane (axis +Z): R the ring radius, r the tube's.</summary>
        static Mesh Torus(float R, float r, int seg, int sides)
        {
            var v = new Vector3[seg * sides]; var n = new Vector3[v.Length]; var tri = new int[seg * sides * 6];
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < sides; j++)
                {
                    float a = i * 2 * Mathf.PI / seg, b = j * 2 * Mathf.PI / sides;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                    n[i * sides + j] = dir * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    v[i * sides + j] = dir * R + n[i * sides + j] * r;
                    int i1 = (i + 1) % seg, j1 = (j + 1) % sides, t = (i * sides + j) * 6;
                    tri[t] = i * sides + j; tri[t + 1] = i1 * sides + j; tri[t + 2] = i * sides + j1;
                    tri[t + 3] = i1 * sides + j; tri[t + 4] = i1 * sides + j1; tri[t + 5] = i * sides + j1;
                }
            var m = new Mesh { name = "wheelTorus", vertices = v, normals = n, triangles = tri }; m.RecalculateBounds(); return m;
        }

        // ------------------------------------------------------------------ per frame

        void SetLed(MeshRenderer r, Color c)
        {
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(EmissionId, c * 4f); _mpb.SetColor(BaseId, c);
            r.SetPropertyBlock(_mpb);
        }

        void LateUpdate()
        {
            if (_root == null || runner == null || runner.Sim == null) return;
            runner.GetInterpolatedPose(out var pos, out var rot);
            _root.SetPositionAndRotation(pos, rot);
            float dt = Mathf.Max(Time.deltaTime, 1e-5f);
            var sim = runner.Sim; var o = sim.Out; var c = sim.Ctl;

            float furlOut = (float)o.JibFurl;   // 1 = fully out
            FurlFraction = 1f - Mathf.Clamp01(furlOut);
            FurlRate = _prevFurl < 0 ? 0f : Mathf.Lerp(FurlRate, -(furlOut - _prevFurl) / dt, 0.3f); _prevFurl = furlOut;
            float rud = (float)o.RudderDeg;
            float rudMax = Mathf.Max(5f, (float)sim.Boat.Hydro.RudderMaxDeg);
            float rudYaw = Mathf.Clamp(-rud * Mathf.Deg2Rad, -0.6f, 0.6f);
            WheelRate = _rudInit ? Mathf.Lerp(WheelRate, (rud - _prevRud) / rudMax * (wheelTurnsLockToLock * 0.5f) / dt, 0.3f) : 0f;
            _prevRud = rud; _rudInit = true;
            float c0 = (float)o.Cant[0], c1 = (float)o.Cant[1];
            CantRate = _cantInit ? Mathf.Lerp(CantRate, Mathf.Max(Mathf.Abs(c0 - _prevCant0), Mathf.Abs(c1 - _prevCant1)) / dt, 0.3f) : 0f;
            _prevCant0 = c0; _prevCant1 = c1; _cantInit = true;
            float winch = 0f;

            for (int i = 0; i < _n; i++)
            {
                ref var it = ref _items[i];
                switch (it.Part)
                {
                    case Part.Wheel: it.Spin.localRotation = Quaternion.AngleAxis(-rud / rudMax * wheelTurnsLockToLock * 0.5f * 360f, Vector3.forward); break;
                    case Part.Tiller: it.Spin.localRotation = SimToUnity.YawLocal(rudYaw); break;
                    case Part.Furler:
                        it.Spin.localRotation = Quaternion.AngleAxis(FurlFraction * furlerTurns * 360f, Vector3.up);
                        Led(ref it, furlOut > 0.98f ? 1 : furlOut < 0.02f ? 0 : 2, dt); break;
                    case Part.Winch:
                    {
                        float sh = (float)(it.Sheet == 0 ? c.MainSheet : c.JibSheet);
                        if (!it.Init) { it.PrevSheet = sh; it.Init = true; }
                        float d = sh - it.PrevSheet; it.PrevSheet = sh;   // sheet units hauled this frame (+ = in? sheet value 0 is in, so + eases)
                        it.Angle += d * winchDegPerUnit;
                        it.Spin.localRotation = Quaternion.AngleAxis(it.Angle, Vector3.up);
                        float rate = Mathf.Clamp(-d / dt / 40f, -1f, 1f);
                        if (Mathf.Abs(rate) > Mathf.Abs(winch)) winch = rate;
                        Led(ref it, _helm != null && _helm.AutoTrim ? 1 : 0, dt); break;
                    }
                    case Part.Pod: Led(ref it, PodState(it.Kind, c), dt); break;
                }
                if (it.Button != null)
                {   // a quick depress and release when the state flips
                    it.Press = Mathf.Max(0f, it.Press - dt / buttonTravel.y);
                    it.Button.localPosition = it.ButtonRest - new Vector3(0, buttonTravel.x * Mathf.Sin(it.Press * Mathf.PI), 0);
                }
            }
            WinchRate = Mathf.Lerp(WinchRate, winch, 0.3f);
        }

        int PodState(DeckStationKind k, SimControls c)
        {
            switch (k)
            {
                case DeckStationKind.Autopilot: return _helm != null && !_helm.Manual ? 1 : 0;
                case DeckStationKind.FoilCant: return c.CantHold == CantHold.Auto ? 1 : c.CantHold == CantHold.WindwardUp ? 2 : 0;
                case DeckStationKind.RideHeight: return c.Rake > 5 ? 2 : c.Rake < 3 ? 3 : 1;
            }
            return 0;
        }

        /// <summary>0 off, 1 green, 2 amber, 3 cyan. Writes the LED only when the code changes; a change also presses the button.</summary>
        void Led(ref Item it, int state, float dt)
        {
            if (state == it.State) return;
            bool first = it.State == int.MinValue;
            it.State = state;
            if (it.Led != null) SetLed(it.Led, state == 1 ? Green : state == 2 ? Amber : state == 3 ? Cyan : Off);
            if (!first) { it.Press = 1f; StateChanged?.Invoke(it.Kind, state); }
        }
    }
}
