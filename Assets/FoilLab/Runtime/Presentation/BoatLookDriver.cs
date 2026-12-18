// BoatLookDriver.cs — the per-frame inputs of boat.js's material patches (phase 6c): setDaylight's bounce / caustic / rim / nav-light colours,
// setSunDir's rim sun, the caustic clock and update()'s nav-light positions, as the globals FoilLabBoatPatch.hlsl reads (BoatLit, BoatSail).
// Put it on the boat's object. Day / night comes from EnvironmentView.Day (app.js calls boat.setDaylight(day ? 1 : 0)); the rim and sail
// back-light sun is the scene's directional light (the sun by day, the moon at night, as app.js passes them).
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public sealed class BoatLookDriver : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] EnvironmentView environment;
        [SerializeField] Light sun;   // optional: RenderSettings.sun when empty

        // look.js LOOK.boat / LOOK.night
        static readonly Color RimColor = Hex(0xffb070), NavRed = Hex(0xff2a1c), NavGreen = Hex(0x22ff6a);
        const float RimStrength = 0.55f, RimPower = 3f, NavRange = 4.5f, NavIntensity = 1.6f;
        // HULL.halfLength × 0.9, HULL.sheerBow + 0.06, HULL.centreZ (Hobie): boat.js's red (port) and green (starboard) bow lights
        static readonly Vector3 NavPortLocal = new Vector3(2.135f * 0.9f, 0.82f, 0.92f), NavStbdLocal = new Vector3(2.135f * 0.9f, 0.82f, -0.92f);   // Unity z = -web z

        static Color Hex(int rgb) => ((Color)new Color32((byte)(rgb >> 16 & 255), (byte)(rgb >> 8 & 255), (byte)(rgb & 255), 255)).linear;
        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        static Vector4 V(Color c) => new Vector4(c.r, c.g, c.b, 0);

        static readonly int BncCol = Shader.PropertyToID("_FlBncCol"), CausCol = Shader.PropertyToID("_FlCausCol"),
            RimCol = Shader.PropertyToID("_FlRimCol"), DayRim = Shader.PropertyToID("_FlDayRim"), RimPow = Shader.PropertyToID("_FlRimPow"),
            RimSun = Shader.PropertyToID("_FlRimSun"), SailSun = Shader.PropertyToID("_FlSailSun"), SailDay = Shader.PropertyToID("_FlSailDay"),
            NavC0 = Shader.PropertyToID("_FlNavC0"), NavC1 = Shader.PropertyToID("_FlNavC1"), NavR = Shader.PropertyToID("_FlNavR"),
            BncTime = Shader.PropertyToID("_FlBncTime"), SailTime = Shader.PropertyToID("_FlSailTime"), SailTimePrev = Shader.PropertyToID("_FlSailTimePrev"),
            NavP0 = Shader.PropertyToID("_FlNavP0"), NavP1 = Shader.PropertyToID("_FlNavP1");
        static readonly int[] SailP = { Shader.PropertyToID("_FlSailP0"), Shader.PropertyToID("_FlSailP1") },
            SailN = { Shader.PropertyToID("_FlSailN0"), Shader.PropertyToID("_FlSailN1") },
            SailC = { Shader.PropertyToID("_FlSailC0"), Shader.PropertyToID("_FlSailC1") };
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Sail bounce (FL_SailBounce in BoatLit): how much of the sunlit sails' light reaches the hull, tramp and crew. 0: off.")]
        [SerializeField, Range(0f, 2f)] float sailBounce = 0.8f;

        float _sailTimeLast; bool _sailTimeSet;
        float _pushedK = float.NaN;   // the day factor the colour globals were last pushed for (NaN: never)

        // the sails as bounce emitters: the sail-cloth renderers under this object, each measured from its (dynamic) mesh in local space
        struct SailEmitter { public MeshRenderer R; public MeshFilter F; public Vector3 Centre, VecArea; public Color Albedo; }
        readonly List<SailEmitter> _sails = new List<SailEmitter>();
        readonly List<MeshRenderer> _rs = new List<MeshRenderer>();
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<int> _tris = new List<int>();
        int _sailFrame;

        /// <summary>Day (1) or night (0), as boat.js's setDaylight gets it.</summary>
        public float Daylight => environment != null && !environment.Day ? 0f : 1f;

        void OnEnable() { _pushedK = float.NaN; _sailFrame = 0; }   // another driver may have been the last writer
        void OnDisable() { for (int i = 0; i < 2; i++) Shader.SetGlobalVector(SailP[i], Vector4.zero); }

        // sail cloth: FoilLab/BoatSail (BoatSailsView's Hobie) or BoatLit in cloth mode (_Cloth.x, imported GLB sails); see-through panes left out
        static bool IsSailCloth(Material m)
        {
            if (m == null || m.shader == null || m.GetTag("RenderType", false) == "Transparent") return false;
            if (m.shader.name == "FoilLab/BoatSail") return true;
            return m.shader.name == "FoilLab/BoatLit" && m.HasProperty(ClothId) && m.GetVector(ClothId).x > 0.5f;
        }
        static readonly int ClothId = Shader.PropertyToID("_Cloth");

        // twice a second: find the sail cloth (built at runtime); every 8 frames: re-measure each piece's shape (trim, furl); every frame: pose
        void UpdateSails()
        {
            if (_sailFrame % 30 == 0)
            {
                _sails.Clear();
                GetComponentsInChildren(false, _rs);
                foreach (var r in _rs)
                {
                    if (!IsSailCloth(r.sharedMaterial)) continue;
                    var f = r.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
                    // shaped in the vertex shader (renderer bounds set far past the mesh's own, e.g. a GLB's procJib): its mesh says nothing
                    var ls = r.transform.lossyScale; float sc = Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                    if (r.bounds.size.magnitude > 2f * sc * f.sharedMesh.bounds.size.magnitude + 0.5f) continue;
                    Color a = Color.black; int na = 0;
                    foreach (var sm in r.sharedMaterials) if (sm != null && sm.HasProperty(BaseColorId)) { a += sm.GetColor(BaseColorId); na++; }
                    _sails.Add(new SailEmitter { R = r, F = f, Albedo = na > 0 ? a / na : new Color(0.8f, 0.8f, 0.8f) });
                }
            }
            if (_sailFrame % 8 == 0)
                for (int s = 0; s < _sails.Count; s++)
                {   // vector area Σ ½ (b−a)×(c−a): a cambered sail's mean normal × its projected area; centre area-weighted
                    var e = _sails[s]; var mesh = e.F != null ? e.F.sharedMesh : null; if (mesh == null) continue;
                    mesh.GetVertices(_verts);
                    Vector3 va = Vector3.zero, c = Vector3.zero; float at = 0;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        mesh.GetTriangles(_tris, sub);
                        for (int t = 0; t + 2 < _tris.Count; t += 3)
                        {
                            Vector3 p0 = _verts[_tris[t]], p1 = _verts[_tris[t + 1]], p2 = _verts[_tris[t + 2]];
                            var x = Vector3.Cross(p1 - p0, p2 - p0) * 0.5f; float ta = x.magnitude;
                            va += x; c += (p0 + p1 + p2) * (ta / 3f); at += ta;
                        }
                    }
                    e.VecArea = va; e.Centre = at > 1e-6f ? c / at : mesh.bounds.center; _sails[s] = e;
                }
            _sailFrame++;
            // one emitter per sail surface: a piece at the same place and facing (either way) as one already taken is a duplicate copy
            // or the cloth's other face, not more sail
            _emit.Clear();
            for (int s = 0; s < _sails.Count; s++)
            {
                var e = _sails[s]; if (e.R == null || !e.R.enabled) continue;
                var m = e.R.localToWorldMatrix; var wa = m.MultiplyVector(e.VecArea); float a = wa.magnitude; if (a < 0.25f) continue;
                var p = m.MultiplyPoint3x4(e.Centre); var nrm = wa / a;
                bool dup = false;
                for (int k = 0; k < _emit.Count && !dup; k++)
                    dup = (_emit[k].P - p).sqrMagnitude < 0.3f * 0.3f && Mathf.Abs(Vector3.Dot(_emit[k].N, nrm)) > 0.9f;
                if (!dup) _emit.Add(new Emitter { P = p, N = nrm, Area = a, Albedo = e.Albedo });
            }
            _emit.Sort((x, y) => y.Area.CompareTo(x.Area));   // the two biggest sails
            for (int i = 0; i < 2; i++)
            {
                if (i >= _emit.Count || sailBounce <= 0f) { Shader.SetGlobalVector(SailP[i], Vector4.zero); continue; }
                var em = _emit[i];
                Shader.SetGlobalVector(SailP[i], new Vector4(em.P.x, em.P.y, em.P.z, Mathf.Sqrt(em.Area / Mathf.PI)));
                Shader.SetGlobalVector(SailN[i], em.N);
                Shader.SetGlobalVector(SailC[i], V(em.Albedo * sailBounce));
            }
        }
        struct Emitter { public Vector3 P, N; public float Area; public Color Albedo; }
        readonly List<Emitter> _emit = new List<Emitter>();

        // the colours depend only on the day factor; the rim power and nav range are constants
        void PushDayColours(float k)
        {
            var bnc = Color.Lerp(new Color(0.012f + 0.088f * k, 0.02f + 0.15f * k, 0.03f + 0.12f * k), new Color(0.3f * k + 0.012f, 0.18f * k + 0.02f, 0.07f * k + 0.03f), 0.28f * k);
            Shader.SetGlobalVector(BncCol, V(bnc));
            Shader.SetGlobalVector(CausCol, V(new Color(0.015f + 0.095f * k, 0.02f + 0.08f * k, 0.03f + 0.04f * k)));
            float nk = 1 - Smooth01(k * 3);   // the moon rim only once it is dark
            Shader.SetGlobalVector(RimCol, V(new Color(0.131f * nk, 0.158f * nk, 0.21f * nk)));
            Shader.SetGlobalVector(DayRim, V(RimColor * (RimStrength * k)));
            Shader.SetGlobalFloat(RimPow, RimPower);
            Shader.SetGlobalFloat(SailDay, k);
            float nav = k < 0.3f ? NavIntensity : 0f;   // nav lights at night only
            Shader.SetGlobalVector(NavC0, V(NavRed * nav)); Shader.SetGlobalVector(NavC1, V(NavGreen * nav));
            Shader.SetGlobalFloat(NavR, NavRange);
            _pushedK = k;
        }

        void LateUpdate()
        {
            float k = Daylight;
            if (k != _pushedK) PushDayColours(k);
            var l = sun != null ? sun : RenderSettings.sun;
            var toSun = l != null ? -l.transform.forward : Vector3.up;
            Shader.SetGlobalVector(RimSun, toSun);
            Shader.SetGlobalVector(SailSun, toSun);
            float st;
            if (runner != null && runner.Sim != null)
            {
                st = (float)runner.RenderTime;   // interpolated pose/water instant: sail flutter and caustics move with the drawn boat, reflection included
                runner.GetInterpolatedPose(out var pos, out var rot);
                Shader.SetGlobalVector(NavP0, pos + rot * NavPortLocal); Shader.SetGlobalVector(NavP1, pos + rot * NavStbdLocal);
            }
            else st = Time.time;
            Shader.SetGlobalFloat(BncTime, st); Shader.SetGlobalFloat(SailTime, st);
            // last frame's sail time, so BoatSail's motion vectors carry the flutter itself and TAA doesn't trail it
            Shader.SetGlobalFloat(SailTimePrev, _sailTimeSet ? _sailTimeLast : st);
            _sailTimeLast = st; _sailTimeSet = true;
            UpdateSails();
        }
    }
}
