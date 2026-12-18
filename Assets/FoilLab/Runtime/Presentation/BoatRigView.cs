// BoatRigView.cs — the Hobie's standing rigging, sheets and tiller gear on screen (phase 6b-2): HobieRig's rods (shrouds, adjusters,
// forestay, jib halyard, the four mainsheet rods, the jib sheet, the tiller bar) as stretched cylinders between their two ends, and
// its fittings (hounds ring, mast cap, clew block, traveller car and block, jib clew ring, fairlead, tiller joint). Driven each
// frame from the sim's output through HobieSails -> HobieRig (replayed against boat.js by BoatSailsParityTests). Put it on the
// same GameObject as BoatSailsView; it shares that view's sail state. Hobie class only.
// Also the three telltales, the windex (turned to the apparent wind; its meshes are BoatBakeView's) and the crew (HobieCrew via BoatCrewDraw) with the parts it drives
// (sheet tail, tiller extension and knob, trapeze wires). The trapeze rings are balls, not boat.js's 3 cm tori;
// materials are FoilLab/BoatLit with boat.js's colour, roughness and metalness (no waterline / bounce patches).
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class BoatRigView : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] Shader boatShader;

        Transform _root;
        HobieRig _rig;
        HobieCrew _crewSim = new HobieCrew();
        BoatCrewDraw _crewDraw;
        bool _firstPerson;
        readonly List<Material> _mats = new List<Material>();
        Mesh _cyl;
        // rods by name, fittings by name
        readonly Dictionary<string, Transform> _rods = new Dictionary<string, Transform>(), _fit = new Dictionary<string, Transform>();   // by name, at build only
        static readonly string[] Tell = { "tell0", "tell1", "tell2" };
        // resolved once after Build: LateUpdate moves these without any name lookups
        Transform[] _shroudS, _shroudP;
        Transform _rTrapW0, _rTrapW1, _rExtension, _rAdjS, _rAdjP, _rForestay, _rJibHalyard, _rTillerBar,
            _travellerTrack;
        readonly Transform[][] _mainSheets = new Transform[4][];
        readonly Transform[][] _jibSheets = new Transform[2][];
        readonly Transform[][] _jibTelltales = new Transform[4][];
        Transform[] _sheetTail;
        readonly Transform[] _rTell = new Transform[3];
        Transform _fExtKnob, _fTrapR0, _fTrapR1, _fHoundsRing, _fMastCap, _fClewBlock, _fTravCar, _fTravBlock, _fJibClewRing, _fJibFairlead, _fTillerUJ;
        BoatSailsView _sailsView; BoatBakeView _bakeView;

        public bool ReplacesDebugCrew => Active;
        public bool Active => _root != null && _root.gameObject.activeSelf;

        public void SetFirstPerson(bool on)
        {
            _firstPerson = on;
            if (_crewDraw != null) _crewDraw.SetFirstPerson(on);
        }

        public bool TryGetCrewEye(out Vector3 eyeWeb)
        {
            if (!Active) { eyeWeb = default; return false; }
            var e = _crewSim.Eye;
            eyeWeb = new Vector3((float)e.x, (float)e.y, (float)e.z);
            return eyeWeb.sqrMagnitude > 1e-6f;
        }

        public bool TryGetTrapRing(int side, out Vector3 ringWeb)
        {
            if (!Active || _rig == null) { ringWeb = default; return false; }
            var r = _rig.TrapRing[side >= 0 ? 0 : 1];
            ringWeb = new Vector3((float)r.Item1, (float)r.Item2, (float)r.Item3);
            return ringWeb.sqrMagnitude > 1e-6f;
        }

        void OnEnable() { if (runner != null) runner.Rebuilt += Refresh; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Refresh; }
        void Awake()
        {
            _sailsView = GetComponent<BoatSailsView>(); _bakeView = GetComponent<BoatBakeView>();
            if (FoilLabLaunch.DeferWorldForMenu) { enabled = false; return; }
            Build();
        }
        void Start() { if (FoilLabLaunch.DeferWorldForMenu) return; Refresh(); }
        void OnDestroy() { foreach (var m in _mats) if (m != null) Destroy(m); if (_cyl != null) Destroy(_cyl); _crewDraw?.Destroy(); }

        void Refresh()
        {
            bool hobie = runner != null && runner.Sim != null && runner.Sim.Boat.Id == "hobie";
            if (_root != null) _root.gameObject.SetActive(hobie);
            _crewSim = new HobieCrew();   // a new sim: the crew snaps to its pose
            if (_crewDraw != null) _crewDraw.SetFirstPerson(_firstPerson);
        }

        static Color Hex(int rgb) => ((Color)new Color32((byte)(rgb >> 16 & 255), (byte)(rgb >> 8 & 255), (byte)(rgb & 255), 255)).linear;

        Material Mat(Shader sh, int hex, float rough, float metal)
        {
            var c = Hex(hex);
            var m = new Material(sh) { name = "boat rig " + hex.ToString("x6") };
            m.SetVector("_BaseColor", new Vector4(c.r, c.g, c.b, 1)); m.SetFloat("_Roughness", rough); m.SetFloat("_Metalness", metal); m.SetFloat("_EnvIntensity", 1);
            _mats.Add(m); return m;
        }

        /// <summary>A closed 8-sided cylinder along +y from 0 to 1, radius 1 (boat.js's unit rod).</summary>
        static Mesh UnitCylinder()
        {
            const int N = 8; var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < N; i++)
            {
                float a = 2 * Mathf.PI * i / N, c = Mathf.Cos(a), s = Mathf.Sin(a);
                v.Add(new Vector3(c, 0, s)); v.Add(new Vector3(c, 1, s)); n.Add(new Vector3(c, 0, s)); n.Add(new Vector3(c, 0, s));
            }
            for (int i = 0; i < N; i++) { int a = 2 * i, b = 2 * ((i + 1) % N); t.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 }); }
            int cb = v.Count; v.Add(Vector3.zero); n.Add(Vector3.down); v.Add(Vector3.up); n.Add(Vector3.up);
            // caps use their own ring copies so the cap normals are flat
            int r0 = v.Count; for (int i = 0; i < N; i++) { float a = 2 * Mathf.PI * i / N; v.Add(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a))); n.Add(Vector3.down); }
            int r1 = v.Count; for (int i = 0; i < N; i++) { float a = 2 * Mathf.PI * i / N; v.Add(new Vector3(Mathf.Cos(a), 1, Mathf.Sin(a))); n.Add(Vector3.up); }
            for (int i = 0; i < N; i++) { int j = (i + 1) % N; t.AddRange(new[] { cb, r0 + j, r0 + i }); t.AddRange(new[] { cb + 1, r1 + i, r1 + j }); }
            var m = new Mesh { name = "unit rod" }; m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }

        GameObject Prim(PrimitiveType type, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(type); Destroy(go.GetComponent<Collider>());
            go.name = name; go.transform.SetParent(_root, false);
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
            return go;
        }

        void Build()
        {
            var sh = boatShader != null ? boatShader : Shader.Find("FoilLab/BoatLit");
            _root = new GameObject("BoatRig").transform; _root.SetParent(transform, false);
            _cyl = UnitCylinder(); _rig = new HobieRig();
            var wire = Mat(sh, 0x374151, 0.3f, 0.85f); var fitting = Mat(sh, 0x2a2f35, 0.45f, 0.45f); var light = Mat(sh, 0x8a939c, 0.35f, 0.8f);
            var cross = Mat(sh, 0x6b7280, 0.3f, 0.8f); var rope = Mat(sh, 0xd9d4c6, 0.85f, 0f);
            BoatMaterialDetails.Set(cross, BoatMaterialDetails.Kind.Anodized);   // alloy tiller bar (Docs/HDRP_BOAT_MATERIALS.md)
            // standing rigging: braided stainless cable (metallic ~0.9, smoothness ~0.66); hardware: polished stainless; running rigging: matte braid (below)
            BoatMaterialDetails.Set(wire, BoatMaterialDetails.Kind.Metal); BoatMaterialDetails.Set(fitting, BoatMaterialDetails.Kind.Metal); BoatMaterialDetails.Set(light, BoatMaterialDetails.Kind.Metal);
            BoatMaterialDetails.Set(rope, BoatMaterialDetails.Kind.Rope);
            void Rod(string n, Material m) { var go = new GameObject(n); go.transform.SetParent(_root, false); go.AddComponent<MeshFilter>().sharedMesh = _cyl; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off; _rods[n] = go.transform; }
            foreach (var n in new[] { "forestay", "jibHalyard" }) Rod(n, wire);
            foreach (var n in new[] { "adjS", "adjP" }) Rod(n, fitting);
            var tell = Mat(sh, 0xd63a2f, 0.7f, 0f);
            foreach (var n in Tell) Rod(n, tell);
            Transform[] Line(string name, Material material)
            {
                var segments = new Transform[5];
                for (int i = 0; i < segments.Length; i++)
                {
                    string segmentName = name + "_" + i;
                    Rod(segmentName, material);
                    segments[i] = _rods[segmentName];
                }
                return segments;
            }

            _shroudS = Line("shroudS", wire); _shroudP = Line("shroudP", wire);   // segmented so the slack leeward shroud can sag
            var mainRope = Mat(sh, 0xe2ddd2, 0.88f, 0f); BoatMaterialDetails.Set(mainRope, BoatMaterialDetails.Kind.Rope);
            for (int i = 0; i < _mainSheets.Length; i++) _mainSheets[i] = Line("mainsheet" + i, mainRope);
            for (int i = 0; i < _jibSheets.Length; i++) _jibSheets[i] = Line("jibSheet" + i, rope);
            _sheetTail = Line("sheetTail", mainRope);
            var portYarn = Mat(sh, 0xbe262f, 0.9f, 0f);
            var starboardYarn = Mat(sh, 0x087c48, 0.9f, 0f);
            BoatMaterialDetails.Set(portYarn, BoatMaterialDetails.Kind.Rope); BoatMaterialDetails.Set(starboardYarn, BoatMaterialDetails.Kind.Rope);
            for (int i = 0; i < _jibTelltales.Length; i++)
                _jibTelltales[i] = Line("jibTelltale" + i, i % 2 == 0 ? starboardYarn : portYarn);

            _travellerTrack = Prim(PrimitiveType.Cube, "travellerTrack", cross).transform;
            _travellerTrack.localScale = new Vector3(0.042f, 0.018f, 1.66f);
            Rod("tillerBar", cross);
            foreach (var n in new[] { "trapW0", "trapW1" }) Rod(n, wire);
            Rod("extension", fitting);
            // fittings (boat.js's primitive sizes)
            _fit["houndsRing"] = Prim(PrimitiveType.Cylinder, "houndsRing", fitting).transform; _fit["houndsRing"].localScale = new Vector3(0.084f, 0.03f, 0.084f);   // r .042, h .06
            _fit["mastCap"] = Prim(PrimitiveType.Cube, "mastCap", fitting).transform; _fit["mastCap"].localScale = new Vector3(0.12f, 0.05f, 0.05f);
            _fit["clewBlock"] = Prim(PrimitiveType.Sphere, "clewBlock", fitting).transform; _fit["clewBlock"].localScale = Vector3.one * 0.06f;
            _fit["travCar"] = Prim(PrimitiveType.Cube, "travCar", fitting).transform; _fit["travCar"].localScale = new Vector3(0.07f, 0.035f, 0.08f);
            _fit["travBlock"] = Prim(PrimitiveType.Sphere, "travBlock", fitting).transform; _fit["travBlock"].localScale = Vector3.one * 0.064f;
            _fit["jibClewRing"] = Prim(PrimitiveType.Sphere, "jibClewRing", light).transform; _fit["jibClewRing"].localScale = Vector3.one * 0.036f;
            _fit["jibFairlead"] = Prim(PrimitiveType.Sphere, "jibFairlead", fitting).transform; _fit["jibFairlead"].localScale = Vector3.one * 0.044f;
            _fit["tillerUJ"] = Prim(PrimitiveType.Sphere, "tillerUJ", fitting).transform; _fit["tillerUJ"].localScale = Vector3.one * 0.04f;
            _fit["extKnob"] = Prim(PrimitiveType.Sphere, "extKnob", fitting).transform; _fit["extKnob"].localScale = Vector3.one * 0.036f;                 // boat.js SphereGeometry(0.018)
            foreach (var n in new[] { "trapR0", "trapR1" }) { _fit[n] = Prim(PrimitiveType.Sphere, n, light).transform; _fit[n].localScale = Vector3.one * 0.04f; }   // boat.js has a 3 cm torus; a ball stands in
            _crewDraw = new BoatCrewDraw(_root, sh, _cyl);
            _crewDraw.SetFirstPerson(_firstPerson);
            Resolve();
        }

        void Resolve()
        {
            _rTrapW0 = _rods["trapW0"]; _rTrapW1 = _rods["trapW1"]; _rExtension = _rods["extension"];
            _rAdjS = _rods["adjS"]; _rAdjP = _rods["adjP"];
            _rForestay = _rods["forestay"]; _rJibHalyard = _rods["jibHalyard"]; _rTillerBar = _rods["tillerBar"];
            for (int i = 0; i < Tell.Length; i++) _rTell[i] = _rods[Tell[i]];
            _fExtKnob = _fit["extKnob"]; _fTrapR0 = _fit["trapR0"]; _fTrapR1 = _fit["trapR1"]; _fHoundsRing = _fit["houndsRing"]; _fMastCap = _fit["mastCap"];
            _fClewBlock = _fit["clewBlock"]; _fTravCar = _fit["travCar"]; _fTravBlock = _fit["travBlock"];
            _fJibClewRing = _fit["jibClewRing"]; _fJibFairlead = _fit["jibFairlead"]; _fTillerUJ = _fit["tillerUJ"];
        }

        static void PutRod(Transform t, in Rod r)
        {
            PutSegment(t, P((r.Ax, r.Ay, r.Az)), P((r.Bx, r.By, r.Bz)), r.Visible ? (float)r.Radius : 0f);
        }

        static void PutSegment(Transform segment, Vector3 a, Vector3 b, float radius)
        {
            var direction = b - a;
            float length = direction.magnitude;
            bool visible = radius > 0f && length > 1e-5f;
            if (segment.gameObject.activeSelf != visible) segment.gameObject.SetActive(visible);
            if (!visible) return;
            segment.localPosition = a;
            segment.localRotation = Quaternion.FromToRotation(Vector3.up, direction / length);
            segment.localScale = new Vector3(radius, length, radius);
        }

        static void PutLine(Transform[] segments, Vector3 a, Vector3 b, Vector3 midpointOffset, float radius)
        {
            var start = a;
            for (int i = 0; i < segments.Length; i++)
            {
                float t = (i + 1f) / segments.Length;
                var end = Vector3.LerpUnclamped(a, b, t) + midpointOffset * (4f * t * (1f - t));
                PutSegment(segments[i], start, end, radius);
                start = end;
            }
        }

        void PutSheet(Transform[] segments, in Rod rod, float slack, float minimumRadius)
        {
            var a = P((rod.Ax, rod.Ay, rod.Az));
            var b = P((rod.Bx, rod.By, rod.Bz));
            var gravity = _root.InverseTransformDirection(Vector3.down);
            float sag = Mathf.Min(slack, Vector3.Distance(a, b) * 0.18f);
            PutLine(segments, a, b, gravity * sag, rod.Visible ? Mathf.Max((float)rod.Radius, minimumRadius) : 0f);
        }

        static Vector3 ClothVector(float[] data, int index) => new Vector3(data[index], data[index + 1], -data[index + 2]);

        void UpdateJibTelltales(HobieSails sails, float windSpeed, float time)
        {
            float airflow = Mathf.InverseLerp(0.4f, 4f, windSpeed);
            for (int i = 0; i < _jibTelltales.Length; i++)
            {
                var segments = _jibTelltales[i];
                // Attach both sides of the yarn pair to the same animated cloth vertex.
                int row = i < 2 ? 3 : 6;
                int index = (row * HobieSails.JibCols + 2) * 3;
                float side = i % 2 == 0 ? 1f : -1f;
                var chord = (ClothVector(sails.JibPos, index + 3) - ClothVector(sails.JibPos, index - 3)).normalized;
                var up = ClothVector(sails.JibPos, index + 3 * HobieSails.JibCols) - ClothVector(sails.JibPos, index - 3 * HobieSails.JibCols);
                // The fore-to-aft chord crossed with up gives a consistently oriented starboard normal.
                var normal = Vector3.Cross(chord, up).normalized * side;
                var a = ClothVector(sails.JibPos, index) + normal * 0.009f;
                bool windward = side != sails.JibLeeSign;
                float flick = Mathf.Sin(time * (windward ? 27f : 22f) + i * 1.9f);
                float luff = (float)sails.Jib.LuffV * airflow * (windward ? 1f : 0.55f);
                var direction = Vector3.Lerp(Vector3.down, chord, airflow)
                    + Vector3.up * (luff * flick * 1.4f)
                    + normal * (0.1f + luff * (0.7f + 0.3f * flick));
                PutLine(segments, a, a + direction.normalized * 0.17f,
                    normal * (0.008f + 0.035f * luff) + Vector3.down * 0.008f,
                    sails.JibVisible && sails.Jib.Furl > 0.25 ? 0.004f : 0f);
            }
        }

        static Vector3 P((double x, double y, double z) p) => new Vector3((float)p.x, (float)p.y, -(float)p.z);

        void LateUpdate()
        {
            if (runner != null && runner.Sim != null && _root != null && _root.gameObject.activeSelf && runner.Sim.Boat.Id != "hobie") { Refresh(); return; }   // a stale Hobie 14 rig inside another class
            if (runner == null || runner.Sim == null || _root == null || !_root.gameObject.activeSelf) return;
            var sails = _sailsView != null ? _sailsView.Sails : null;
            if (sails == null) return;
            runner.GetInterpolatedPose(out var pos, out var rot);
            _root.SetPositionAndRotation(pos, rot);
            var o = runner.Sim.Out;
            int crewMode = runner.Sim.DirectCrew.Active ? o.CrewStance : (o.CrewMode == CrewMode.Trapeze ? 2 : o.CrewMode == CrewMode.Hike ? 1 : 0);
            _crewSim.Update(crewMode, o.CrewSide, o.CrewX, o.CrewLever, Time.deltaTime);
            _rig.Update(sails, System.Math.Max(-0.6, System.Math.Min(0.6, -o.RudderDeg * System.Math.PI / 180)), o.Awa, _crewSim);
            _crewDraw.Apply(_crewSim);
            PutRod(_rTrapW0, _rig.TrapWire[0]); PutRod(_rTrapW1, _rig.TrapWire[1]); PutRod(_rExtension, _rig.Extension);
            _fExtKnob.localPosition = P(_rig.ExtKnob); _fTrapR0.localPosition = P(_rig.TrapRing[0]); _fTrapR1.localPosition = P(_rig.TrapRing[1]);
            {   // the leeward shroud goes slack and sags into a shallow catenary; the windward one is loaded bar-taut
                float lee = Mathf.Lerp(0.14f, 0.02f, Mathf.Clamp01((float)sails.Main.Load * 2f));
                bool starboardLee = sails.JibLeeSign > 0;
                PutSheet(_shroudS, _rig.ShroudS, starboardLee ? lee : 0.004f, 0.004f);
                PutSheet(_shroudP, _rig.ShroudP, starboardLee ? 0.004f : lee, 0.004f);
            }
            PutRod(_rAdjS, _rig.AdjusterS); PutRod(_rAdjP, _rig.AdjusterP);
            PutRod(_rForestay, _rig.Forestay); PutRod(_rJibHalyard, _rig.JibHalyard); PutRod(_rTillerBar, _rig.TillerBar);
            float mainSlack = Mathf.Lerp(0.035f, 0f, Mathf.Clamp01((float)sails.Main.Load * 2f));
            float jibSlack = Mathf.Lerp(0.12f, 0f, Mathf.Clamp01((float)sails.Jib.Load * 2f));
            PutSheet(_mainSheets[0], _rig.Sheet0, mainSlack, 0.0045f);
            PutSheet(_mainSheets[1], _rig.Sheet1, mainSlack, 0.0045f);
            PutSheet(_mainSheets[2], _rig.Sheet2, mainSlack, 0.0045f);
            PutSheet(_mainSheets[3], _rig.Sheet3, mainSlack, 0.0045f);
            PutSheet(_sheetTail, _rig.SheetTail, 0.08f + mainSlack, 0.0045f);
            PutSheet(_jibSheets[0], _rig.JibSheet1, jibSlack, 0.004f);
            PutSheet(_jibSheets[1], _rig.JibSheet2, 0.025f + jibSlack * 0.4f, 0.004f);
            UpdateJibTelltales(sails, (float)o.Aws, (float)o.T);
            for (int i = 0; i < _rTell.Length; i++) PutRod(_rTell[i], _rig.Telltales[i]);
            var wx = _bakeView != null ? _bakeView.Windex : null;
            if (wx != null) { wx.localPosition = P(_rig.Windex); wx.localRotation = SimToUnity.YawLocal(_rig.WindexYaw); }   // boat.js: windex.rotation.y = -awaLocal
            var car = P(_rig.TravCar);
            _travellerTrack.localPosition = new Vector3(car.x, car.y - 0.026f, 0f);
            _fHoundsRing.localPosition = P(_rig.Hounds);
            _fMastCap.localPosition = P(_rig.MastCap); _fMastCap.localRotation = SimToUnity.YawLocal(_rig.MastCapYaw);
            _fClewBlock.localPosition = P(_rig.ClewBlock); _fTravCar.localPosition = P(_rig.TravCar); _fTravBlock.localPosition = P(_rig.TravBlock);
            _fJibClewRing.localPosition = P(_rig.JibClewRing); _fJibFairlead.localPosition = P(_rig.JibFairlead); _fTillerUJ.localPosition = P(_rig.TillerUJ);
            // rudder yaw is the pivots' (BoatBakeView); the tiller bar above already follows it
        }
    }
}
