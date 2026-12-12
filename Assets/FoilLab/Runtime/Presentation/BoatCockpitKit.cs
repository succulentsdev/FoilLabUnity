// BoatCockpitKit.cs — procedural helm hardware for the boats whose baked models bring none (Docs/HDRP_BOAT_MATERIALS.md, cockpit pass), built from class references
// (see BuildImoca / BuildAc75): IMOCA tillers, folding seats, cuddy-roof screens and line clutches; AC75 pod wheel, button panels, winches (from supplied cockpit photos).
// Everything hangs on the class model's root, so it heaves, heels and sails with the boat; positions come from the Helm camera profile and the DeckLayout
// stations, in the sim frame (+x bow, +y up, +z starboard) and are mirrored to Unity's z. Built once per model; meshes, materials and the readout texture
// belong to the kit and go with it (OnDestroy). No per-frame work.
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class BoatCockpitKit : MonoBehaviour
    {
        public static bool Wanted(string id) => id == "imoca" || id == "ac75";

        readonly List<Object> _own = new List<Object>();

        /// <summary>Hang the kit on a class model's root (once). Does nothing for classes that don't need it.</summary>
        public static void Attach(Transform modelRoot, string id)
        {
            if (modelRoot == null || !Wanted(id) || modelRoot.Find("CockpitKit") != null) return;
            var shader = Shader.Find("FoilLab/BoatLit"); if (shader == null) return;
            var go = new GameObject("CockpitKit"); go.transform.SetParent(modelRoot, false);
            go.AddComponent<BoatCockpitKit>().Build(BoatClasses.Create(id), shader);
        }

        void OnDestroy() { foreach (var o in _own) if (o != null) Destroy(o); }

        static Vector3 U(double x, double y, double z) => new Vector3((float)x, (float)y, -(float)z);

        void Build(BoatParams b, Shader sh)
        {
            var prof = CameraModel.ProfileFor(b);
            var carbon = Mat(sh, new Color(0.02f, 0.02f, 0.022f), BoatMaterialDetails.Kind.Carbon);
            var metal = Mat(sh, new Color(0.62f, 0.63f, 0.65f), BoatMaterialDetails.Kind.Metal);
            var grip = Mat(sh, new Color(0.018f, 0.018f, 0.018f), BoatMaterialDetails.Kind.None); grip.SetFloat("_Roughness", 0.85f); grip.SetFloat("_EnvIntensity", 0.4f);   // rubber / closed-cell foam
            if (b.Id == "imoca") BuildImoca(prof, sh, carbon, metal, grip); else BuildAc75(b, prof, sh, carbon, metal);
        }

        // IMOCA 60 (foiler): per the class photos and tours (Charal / Prysmian / Aviva coverage): no steering wheel on a modern foiler. The skipper sits on a folding seat
        // under the fixed cuddy and steers with a carbon tiller and extension, one set each side; the grinder pedestal and the winches are in the pit (in the bake); the
        // instrument screens sit in a row on the cuddy's aft face where the skipper can see them.
        void BuildImoca(BoatCameraProfile prof, Shader sh, Material carbon, Material metal, Material grip)
        {
            double floor = prof.HelmDeckY, hx = prof.HelmX;
            for (int s = -1; s <= 1; s += 2)
            {
                double z = s * prof.HelmRailZ;
                // fold-down helm seat (as in the class photos): a moulded carbon shell with a thin padded cushion and a raked back pad, on a slim tubular frame that
                // splays to the sole; the cushion tips a few degrees aft, the back leans back ~12 degrees
                var foam = Mat(sh, new Color(0.035f, 0.035f, 0.04f), BoatMaterialDetails.Kind.None); foam.SetFloat("_Roughness", 0.8f); foam.SetFloat("_EnvIntensity", 0.4f);
                double sx = hx - 0.05, sy = floor + 0.44;
                Add("SeatShell", Box(0.44f, 0.03f, 0.40f), carbon, U(sx, sy, z), Quaternion.Euler(0, 0, 3f));
                Add("SeatCushion", Box(0.40f, 0.05f, 0.36f), foam, U(sx, sy + 0.04, z), Quaternion.Euler(0, 0, 3f));
                Add("SeatCushionEdge", Box(0.36f, 0.04f, 0.34f), foam, U(sx, sy + 0.075, z), Quaternion.Euler(0, 0, 3f));
                Add("SeatBackShell", Box(0.03f, 0.34f, 0.40f), carbon, U(sx - 0.22, sy + 0.20, z), Quaternion.Euler(0, 0, -12f));
                Add("SeatBackPad", Box(0.05f, 0.30f, 0.35f), foam, U(sx - 0.195, sy + 0.21, z), Quaternion.Euler(0, 0, -12f));
                for (int k = -1; k <= 1; k += 2)
                {
                    Add("SeatFrame", Cylinder(0.014f, 0.014f, 0.50f, 8), metal, U(sx + 0.14, sy - 0.22, z + k * 0.17), Quaternion.Euler(0, 0, 12f));   // front legs, splayed forward
                    Add("SeatFrame", Cylinder(0.014f, 0.014f, 0.47f, 8), metal, U(sx - 0.14, sy - 0.215, z + k * 0.17), Quaternion.Euler(0, 0, -10f));
                }
                Add("SeatCross", Cylinder(0.012f, 0.012f, 0.34f, 8), metal, U(sx, sy - 0.30, z), Quaternion.Euler(90f, 0, 0));
                // tiller: a stout arm from the rudder head aft, then an extension angled up and forward to a rubber grip, within the skipper's reach
                double tz = z * 0.62, ty = floor + 0.30;
                Add("TillerArm", Box(1.05f, 0.04f, 0.04f), carbon, U(hx - 0.95 + 0.525 + 0.0, ty, tz), Quaternion.identity);
                Add("TillerHead", Cylinder(0.05f, 0.05f, 0.07f, 14), metal, U(hx - 1.45, ty, tz), Quaternion.identity);
                var ext = Quaternion.Euler(0, 0, 28f);
                Add("TillerExt", Box(0.62f, 0.022f, 0.022f), carbon, U(hx + 0.10 + 0.26, ty + 0.13, tz), ext);
                Add("TillerGrip", Cylinder(0.017f, 0.017f, 0.16f, 10), grip, U(hx + 0.10 + 0.62, ty + 0.30, tz), Quaternion.Euler(0, 0, 90f - 28f));
            }
            // three instrument screens hung under the aft edge of the cuddy roof (glb Coachroof: the roof overhangs the cockpit to x = -7.5, underside y ~2.75 at
            // x = -7.0, top ~2.86), facing aft and tipped down 18 degrees to the helm stations, where the skipper sees them sitting under the cuddy or standing
            var bezel = Mat(sh, new Color(0.02f, 0.02f, 0.022f), BoatMaterialDetails.Kind.None); bezel.SetFloat("_Roughness", 0.7f); bezel.SetFloat("_EnvIntensity", 0.25f);
            var pages = new[] { ScreenMat(sh, "18.6", 11), ScreenMat(sh, "24.3", 15), ScreenMat(sh, "125", 7) };   // TWS, boat speed, TWA: decorative, not live
            var face = Quaternion.LookRotation(Vector3.left, Vector3.up) * Quaternion.Euler(-18f, 0, 0);   // local +z -> aft, tipped down
            for (int i = -1; i <= 1; i++)
            {
                var c = U(-7.12, 2.62, i * 0.32);
                Add("ScreenHanger", Box(0.04f, 0.06f, 0.04f), carbon, U(-7.12, 2.72, i * 0.32), Quaternion.identity);
                Add("ScreenFrame", Box(0.26f, 0.18f, 0.03f), bezel, c, face);
                Add("Screen", Quad(0.23f, 0.15f), pages[i + 1], c + face * (Vector3.forward * 0.017f), face);
            }
            // line clutches: a bank of five each side on the aft end of the cuddy roof, tails led aft over the edge toward the pit winches (Charal / Prysmian
            // cockpit photos). Black bodies, levers in the usual colour code.
            var body = bezel;
            var lever = new[] { Mat(sh, new Color(0.55f, 0.03f, 0.02f), BoatMaterialDetails.Kind.None), Mat(sh, new Color(0.04f, 0.12f, 0.5f), BoatMaterialDetails.Kind.None), Mat(sh, new Color(0.5f, 0.5f, 0.5f), BoatMaterialDetails.Kind.None) };
            var line = new[] { Mat(sh, new Color(0.75f, 0.72f, 0.6f), BoatMaterialDetails.Kind.None), Mat(sh, new Color(0.6f, 0.08f, 0.04f), BoatMaterialDetails.Kind.None), Mat(sh, new Color(0.05f, 0.2f, 0.55f), BoatMaterialDetails.Kind.None) };
            foreach (var l in line) l.SetFloat("_Roughness", 0.9f);
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 5; k++)
                {
                    double z = s * (0.55 + k * 0.11), y = 2.86 + 0.033;
                    Add("Clutch", Box(0.13f, 0.065f, 0.05f), body, U(-6.85, y, z), Quaternion.identity);
                    Add("ClutchLever", Box(0.11f, 0.014f, 0.036f), lever[k % 3], U(-6.86, y + 0.04, z), Quaternion.Euler(0, 0, 6f));
                    Add("ClutchLine", Cylinder(0.006f, 0.006f, 0.24f, 6), line[(k + 1) % 3], U(-7.03, y - 0.02, z), Quaternion.Euler(0, 0, 90f));   // tail to the roof edge
                }
        }

        // AC75, from the supplied cockpit photos (2024-era Cup boat pods): an open-topped carbon pod with a large, thin-rimmed black wheel (~0.58 m) on a shaft from the forward
        // bulkhead, three spokes in a Y (one up, two down), a bolted metal hub, and two small black button panels (green / orange / blue / yellow / red buttons) fixed to the
        // bulkhead either side of the wheel; a winch with an orange base ring and a coil of rope beside it; a grey cloth mat over the sole. No console box, no visible display.
        void BuildAc75(BoatParams b, BoatCameraProfile prof, Shader sh, Material carbon, Material metal)
        {
            var layout = DeckLayouts.For(b);
            var red = Mat(sh, new Color(0.7f, 0.02f, 0.02f), BoatMaterialDetails.Kind.None); var grn = Mat(sh, new Color(0.02f, 0.45f, 0.08f), BoatMaterialDetails.Kind.None);
            var amb = Mat(sh, new Color(0.7f, 0.35f, 0.02f), BoatMaterialDetails.Kind.None); var blu = Mat(sh, new Color(0.03f, 0.12f, 0.6f), BoatMaterialDetails.Kind.None);
            var yel = Mat(sh, new Color(0.7f, 0.6f, 0.02f), BoatMaterialDetails.Kind.None);
            var rope = Mat(sh, new Color(0.35f, 0.31f, 0.24f), BoatMaterialDetails.Kind.None); rope.SetFloat("_Roughness", 0.9f);
            var orange = Mat(sh, new Color(0.8f, 0.2f, 0.01f), BoatMaterialDetails.Kind.None); orange.SetFloat("_Roughness", 0.45f);
            var mat = Mat(sh, new Color(0.10f, 0.10f, 0.095f), BoatMaterialDetails.Kind.NonSkid);   // the grey cloth mat over the sole
            double floor = prof.HelmDeckY; float wheelR = 0.29f, rim = 0.013f;
            for (int s = -1; s <= 1; s += 2)
            {
                double z = s * prof.HelmRailZ, px = prof.HelmX + 0.62, pz = z * 0.85, hy = floor + 0.60;
                Add("SoleMat", Box(1.5f, 0.012f, 0.62f), mat, U(prof.HelmX + 0.3, floor + 0.008, pz), Quaternion.identity);
                // the pod's forward bulkhead the shaft and button panels are fixed to (pod spans |z| 0.75 .. 1.95, DeckLayouts)
                Add("PodBulkhead", Box(0.04f, 0.85f, 1.12f), carbon, U(px + 0.36, floor + 0.425, s * 1.35), Quaternion.identity);
                // wheel: on a horizontal shaft from the bulkhead, its plane nearly upright and tilted back ~10 degrees to the helm
                Add("WheelShaft", Cylinder(0.022f, 0.022f, 0.34f, 12), metal, U(px + 0.17, hy, pz), Quaternion.Euler(0, 0, 90f));
                var wc = U(px, hy, pz);
                var n = new Vector3(-Mathf.Cos(10f * Mathf.Deg2Rad), Mathf.Sin(10f * Mathf.Deg2Rad), 0); var q = Quaternion.FromToRotation(Vector3.up, n);
                Add("WheelRim", Torus(wheelR, rim, 48, 10), carbon, wc, q);
                Add("WheelHub", Cylinder(0.072f, 0.072f, 0.045f, 24), metal, wc, q);
                Add("WheelHubRing", Cylinder(0.048f, 0.048f, 0.052f, 20), carbon, wc, q);
                for (int k = 0; k < 3; k++) { var sq = q * Quaternion.Euler(0, k * 120f + 90f, 0); Add("WheelSpoke", Box(wheelR * 0.97f, 0.012f, 0.034f), carbon, wc + sq * (Vector3.right * wheelR * 0.5f), sq); }
                // button panels on the bulkhead, high on either side of the wheel; buttons face aft
                var pm = new[] { new[] { red, grn, amb, blu }, new[] { yel, amb, grn, red } };
                for (int side = -1; side <= 1; side += 2)
                {
                    double bx = px + 0.30, bz = pz + side * 0.26, by = hy + 0.22;
                    Add("ButtonPanel", Box(0.012f, 0.07f, 0.10f), carbon, U(bx, by, bz), Quaternion.identity);
                    for (int k = 0; k < 4; k++)
                        Add("PanelButton", Cylinder(0.008f, 0.008f, 0.012f, 8), pm[(side + 1) / 2][k], U(bx - 0.010, by + ((k / 2) - 0.5) * 0.034, bz + ((k % 2) - 0.5) * 0.04), Quaternion.Euler(0, 0, 90f));
                }
            }
            if (layout == null) return;
            foreach (var st in layout.Stations)   // sheet stations: a winch with an orange base ring and a rope coil, as in the pod photos
                if (st.Kind == DeckStationKind.MainSheet || st.Kind == DeckStationKind.JibSheet)
                {
                    double fy = layout.FloorAt(st.X, st.Z, out double f) ? f : prof.HelmDeckY;
                    Add("WinchBase", Cylinder(0.125f, 0.125f, 0.03f, 24), orange, U(st.X, fy + 0.015, st.Z), Quaternion.identity);
                    Add("WinchDrum", Cylinder(0.095f, 0.085f, 0.16f, 24), carbon, U(st.X, fy + 0.11, st.Z), Quaternion.identity);
                    Add("WinchRope", Torus(0.092f, 0.012f, 24, 8), rope, U(st.X, fy + 0.10, st.Z), Quaternion.identity);
                    Add("WinchCap", Cylinder(0.07f, 0.07f, 0.025f, 20), metal, U(st.X, fy + 0.2, st.Z), Quaternion.identity);
                }
        }

        Material Mat(Shader sh, Color linear, BoatMaterialDetails.Kind kind)
        {
            var m = new Material(sh) { name = "cockpit " + kind };
            m.SetVector("_BaseColor", new Vector4(linear.r, linear.g, linear.b, 1)); m.SetFloat("_Roughness", 0.5f); m.SetFloat("_Metalness", 0f); m.SetFloat("_EnvIntensity", 1f); m.SetFloat("_Cull", 0f);   // two-sided: the little primitives carry no winding promise
            BoatMaterialDetails.Set(m, kind);
            if (kind == BoatMaterialDetails.Kind.Carbon || kind == BoatMaterialDetails.Kind.NonSkid) m.SetFloat("_EnvIntensity", 0.6f);   // dark satin parts, not mirrors
            _own.Add(m); return m;
        }

        void Add(string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot)
        {
            var g = new GameObject(name); g.transform.SetParent(transform, false); g.transform.SetLocalPositionAndRotation(pos, rot);
            g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; _own.Add(mesh);
        }

        // ---- meshes ---------------------------------------------------------------------------------------------------------------

        static Mesh Cylinder(float r0, float r1, float h, int seg)
        {
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float slope = (r0 - r1) / h;
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2, c = Mathf.Cos(a), s = Mathf.Sin(a); var n = new Vector3(c, slope, s).normalized;
                v.Add(new Vector3(c * r0, -h * 0.5f, s * r0)); nrm.Add(n); uv.Add(new Vector2(i / (float)seg, 0));
                v.Add(new Vector3(c * r1, h * 0.5f, s * r1)); nrm.Add(n); uv.Add(new Vector2(i / (float)seg, 1));
            }
            for (int i = 0; i < seg; i++) { int a = i * 2; t.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 }); }
            int cb = v.Count; v.Add(new Vector3(0, h * 0.5f, 0)); nrm.Add(Vector3.up); uv.Add(Vector2.one * 0.5f);
            for (int i = 0; i < seg; i++) { float a = i / (float)seg * Mathf.PI * 2, a2 = (i + 1) / (float)seg * Mathf.PI * 2; int k = v.Count;
                v.Add(new Vector3(Mathf.Cos(a) * r1, h * 0.5f, Mathf.Sin(a) * r1)); v.Add(new Vector3(Mathf.Cos(a2) * r1, h * 0.5f, Mathf.Sin(a2) * r1)); nrm.Add(Vector3.up); nrm.Add(Vector3.up);
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f)); uv.Add(new Vector2(0.5f + Mathf.Cos(a2) * 0.5f, 0.5f + Mathf.Sin(a2) * 0.5f));
                t.AddRange(new[] { cb, k + 1, k }); }
            return Finish(v, nrm, uv, t);
        }

        /// <summary>A ring in the local XZ plane (axis +Y): major radius R, tube radius r.</summary>
        static Mesh Torus(float R, float r, int seg, int tube)
        {
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                for (int j = 0; j <= tube; j++)
                {
                    float b = j / (float)tube * Mathf.PI * 2; var n = d * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                    v.Add(d * R + n * r); nrm.Add(n); uv.Add(new Vector2(i * 6f / seg, j / (float)tube));
                }
            }
            for (int i = 0; i < seg; i++) for (int j = 0; j < tube; j++)
            { int a = i * (tube + 1) + j, c = (i + 1) * (tube + 1) + j; t.AddRange(new[] { a, a + 1, c, a + 1, c + 1, c }); }
            return Finish(v, nrm, uv, t);
        }

        /// <summary>A box of the given size centred on the origin.</summary>
        static Mesh Box(float lx, float ly, float lz)
        {
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 h = new Vector3(lx, ly, lz) * 0.5f;
            void Face(Vector3 n, Vector3 u, Vector3 w)
            {
                int k = v.Count; var c = Vector3.Scale(n, h);
                v.Add(c - Vector3.Scale(u, h) - Vector3.Scale(w, h)); v.Add(c + Vector3.Scale(u, h) - Vector3.Scale(w, h));
                v.Add(c + Vector3.Scale(u, h) + Vector3.Scale(w, h)); v.Add(c - Vector3.Scale(u, h) + Vector3.Scale(w, h));
                for (int i = 0; i < 4; i++) nrm.Add(n);
                uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.one); uv.Add(Vector2.up);
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });   // clockwise seen from outside (Unity front face)
            }
            Face(Vector3.right, Vector3.up, Vector3.forward); Face(Vector3.left, Vector3.up, Vector3.back);
            Face(Vector3.up, Vector3.forward, Vector3.right); Face(Vector3.down, Vector3.forward, Vector3.left);
            Face(Vector3.forward, Vector3.right, Vector3.up); Face(Vector3.back, Vector3.right, Vector3.down);
            return Finish(v, nrm, uv, t);
        }

        static Mesh Quad(float w, float h)
        {
            var v = new List<Vector3> { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0) };
            var n = new List<Vector3> { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            var uv = new List<Vector2> { Vector2.right, Vector2.zero, Vector2.up, Vector2.one };   // the face is seen from +z, so u runs against x
            return Finish(v, n, uv, new List<int> { 0, 1, 2, 0, 2, 3 });
        }

        static Mesh Finish(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            var m = new Mesh { name = "cockpit kit" }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(true); return m;
        }

        // ---- readout ----------------------------------------------------------------------------------------------------------------

        Material ScreenMat(Shader sh, string text, int bar)
        {
            var m = Mat(sh, Color.white, BoatMaterialDetails.Kind.None);
            m.SetTexture("_BaseMap", Readout(text, bar)); m.SetColor("_EmissionColor", new Color(0.02f, 0.04f, 0.045f, 1));
            m.SetFloat("_Roughness", 0.75f); m.SetFloat("_EnvIntensity", 0.06f);   // matte anti-glare film: a glossy screen mirrors the low sun and the digits vanish
            return m;
        }

        static readonly string[] Digits = { "abcdef", "bc", "abdeg", "abcdg", "bcfg", "acdfg", "acdefg", "abc", "abcdefg", "abcdfg" };

        /// <summary>A 128x64 display: a dark screen with up to three seven-segment digits (and a decimal point) and a bar graph. Decorative (not live).</summary>
        Texture2D Readout(string text, int bar)
        {
            const int W = 128, H = 64; var px = new Color32[W * H];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(4, 8, 10, 255);
            void Rect(int x0, int y0, int w, int h, Color32 c) { for (int y = y0; y < y0 + h && y < H; y++) for (int x = x0; x < x0 + w && x < W; x++) px[y * W + x] = c; }
            var on = new Color32(120, 235, 235, 255); var dim = new Color32(40, 80, 90, 255);
            int x = 14;
            foreach (var ch in text)
            {
                if (ch == '.') { Rect(x - 6, 18, 4, 4, on); x += 2; continue; }
                if (ch < '0' || ch > '9') continue;
                Digit(x, 18, Seg(Digits[ch - '0']), on); x += 28;
            }
            Rect(100, 22, 18, 4, dim); Rect(100, 22, 12, 4, on);   // unit tick
            for (int i = 0; i < 20; i++) Rect(10 + i * 5, 6, 3, 6, i < bar ? on : dim);   // bar graph
            void Digit(int ox, int oy, bool[] s, Color32 c)
            {   // 20 wide x 36 tall, 4 thick
                if (s[0]) Rect(ox + 3, oy + 32, 14, 4, c); if (s[1]) Rect(ox + 16, oy + 18, 4, 14, c); if (s[2]) Rect(ox + 16, oy + 4, 4, 14, c);
                if (s[3]) Rect(ox + 3, oy, 14, 4, c); if (s[4]) Rect(ox, oy + 4, 4, 14, c); if (s[5]) Rect(ox, oy + 18, 4, 14, c); if (s[6]) Rect(ox + 3, oy + 16, 14, 4, c);
            }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true, false) { name = "cockpit readout", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels32(px); t.Apply(true, true); _own.Add(t); return t;
        }

        static bool[] Seg(string on) { var s = new bool[7]; foreach (var ch in on) s[ch - 'a'] = true; return s; }
    }
}
