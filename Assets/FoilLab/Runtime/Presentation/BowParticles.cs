// BowParticles.cs — Shuriken layers over the bow sheet (BowSheetView): surface whitewash blobs that fade slowly, ballistic droplets thrown from the
// sheet lip and a thin mist. Rates, speeds and sizes derive from each hull's film flow / launch speed / hull speed (HullFx), so at light-air speed
// there is a little wash and almost no airborne water, and the spray builds up with speed. Everything is world space; textures are procedural (BowParticle.shader).
using UnityEngine;
using UnityEngine.Rendering;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowParticles : System.IDisposable
    {
        public float Gain = 1f;
        readonly ParticleSystem _foam, _drops, _mist;
        readonly Material _mFoam, _mDrops, _mMist;
        readonly GameObject _root;
        readonly System.Random _rng = new System.Random(7731);
        readonly float[] _acc = new float[3 * 2 * FoilSim.MaxHullEmitters];
        double _lastT = double.NaN;

        float R() => (float)_rng.NextDouble();
        float R(float a, float b) => a + (b - a) * R();

        public BowParticles(Transform parent, Shader shader, int layer)
        {
            _root = new GameObject("BowParticles") { layer = layer };
            _root.transform.SetParent(parent, false);
            _mFoam = Mat(shader, 0, 0.9f, 0.95f); _mDrops = Mat(shader, 1, 0.5f, 1.15f); _mMist = Mat(shader, 1, 1f, 1f);
            _foam = Make("Whitewash", _mFoam, ParticleSystemRenderMode.HorizontalBillboard, 6000, 0f, layer, true);
            _drops = Make("Droplets", _mDrops, ParticleSystemRenderMode.Billboard, 12000, 1f, layer, false);
            _mist = Make("Mist", _mMist, ParticleSystemRenderMode.Billboard, 4000, 0.04f, layer, false);
        }

        static Material Mat(Shader s, float mode, float soft, float bright)
        {
            var m = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
            m.SetFloat("_Mode", mode); m.SetFloat("_Softness", soft); m.SetFloat("_Brightness", bright);
            return m;
        }

        ParticleSystem Make(string name, Material m, ParticleSystemRenderMode mode, int max, float gravity, int layer, bool grow)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(_root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false; main.loop = true; main.maxParticles = max;
            main.gravityModifier = gravity; main.startSpeed = 0; main.startLifetime = 1; main.startSize = 0.1f;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            if (grow)   // whitewash: pops in, holds, then a long fade
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                          new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.08f), new GradientAlphaKey(0.55f, 0.45f), new GradientAlphaKey(0, 1) });
            else
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                          new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.06f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, grow ? 0.55f : 1f), new Keyframe(1, grow ? 1.7f : (gravity > 0.5f ? 0.8f : 2.2f))));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode; r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.maxParticleSize = 2f;
            ps.Play();
            return ps;
        }

        static Vector3 Dir(V3 d) => SimToUnity.Direction(d);

        public void Push(WaterUniformDriver d, WaveModel waves)
        {
            double t = d.SeaTime;
            float dt = double.IsNaN(_lastT) ? 0f : (float)(t - _lastT);
            _lastT = t;
            if (dt <= 0 || dt > 0.25f || d.CamUnder) { if (dt > 0.25f || d.CamUnder) System.Array.Clear(_acc, 0, _acc.Length); return; }
            for (int h = 0; h < d.HullFxCount; h++)
            {
                var hull = d.Hulls[h];
                if (!hull.Wet) continue;
                float kt = (float)hull.Speed * 1.944f;
                for (int s = 0; s < 2; s++)
                {
                    int side = s == 0 ? -1 : 1;
                    double flow = hull.FilmFlow(side);
                    float strength = Gain * (float)(flow / (flow + 0.0024));
                    float spd = (float)hull.FilmSpeed(side);
                    if (strength < 0.015f || spd < 0.25f) continue;
                    int k = (h * 2 + s) * 3;
                    float breaking = (float)hull.Breaking(side);
                    var outward = Dir(hull.Right) * side;
                    var fwd = Dir(hull.Fwd);
                    float run = (float)hull.Entry.Run;

                    // whitewash: along the root of the sheet, from the stem aft
                    _acc[k] += dt * (170f * strength * (0.5f + Mathf.Min(kt, 14f) / 14f));
                    while (_acc[k] >= 1f)
                    {
                        _acc[k] -= 1f;
                        double f = R(0.0f, 0.5f) * (0.2 + 0.8 * R());
                        var lip = hull.Lip(side, f, waves, t);
                        double y = waves != null ? waves.HeightAt(lip.x, lip.z, t) : hull.Bow.y;
                        var p = SimToUnity.Point(lip.x, y + 0.01, lip.z) - outward * R(0.0f, 0.06f) + outward * R(-0.04f, 0.14f);
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = p, velocity = outward * R(0.03f, 0.18f) - fwd * 0.05f,
                            startSize = R(0.06f, 0.15f) * (0.8f + 0.5f * strength),
                            startLifetime = R(3.0f, 5.5f),
                            startColor = new Color(1, 1, 1, Mathf.Clamp01(0.16f + 0.3f * strength) * R(0.5f, 1f)),
                            rotation = R(0, 360f)
                        };
                        _foam.Emit(ep, 1);
                    }

                    // droplets thrown off the lip: nothing at light-air speed, building from ~3.5 kt
                    float over = Mathf.Max(0f, (kt - 3.2f) / 10f);
                    _acc[k + 1] += dt * 1500f * strength * Mathf.Pow(over, 1.5f) * (0.5f + breaking);
                    while (_acc[k + 1] >= 1f)
                    {
                        _acc[k + 1] -= 1f;
                        double f = R(0.02f, 0.38f);
                        var lip = hull.Lip(side, f, waves, t);
                        float up = Mathf.Clamp(0.4f * spd * R(0.25f, 1.2f) * (0.7f + breaking), 0.25f, 6f);
                        var v = Vector3.up * up + outward * (spd * 0.22f * R(0.2f, 1f)) + fwd * (spd * 0.25f * R(0.3f, 1f)) + new Vector3(R(-.2f, .2f), 0, R(-.2f, .2f));
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = SimToUnity.Point(lip) + outward * R(0, 0.05f), velocity = v,
                            startSize = R(0.006f, 0.024f), startLifetime = Mathf.Clamp(2f * up / 9.81f, 0.15f, 1.4f),
                            startColor = new Color(1, 1, 1, R(0.55f, 1f))
                        };
                        _drops.Emit(ep, 1);
                    }
                    // mist: aerated haze once the sheet is really working
                    float mover = Mathf.Max(0f, (kt - 6f) / 8f);
                    _acc[k + 2] += dt * 320f * strength * Mathf.Pow(mover, 1.2f) * (0.5f + breaking);
                    while (_acc[k + 2] >= 1f)
                    {
                        _acc[k + 2] -= 1f;
                        var lip = hull.Lip(side, R(0.02f, 0.45f), waves, t);
                        float up = Mathf.Clamp(0.2f * spd * R(0.2f, 1f), 0.2f, 3f);
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = SimToUnity.Point(lip), velocity = Vector3.up * up + outward * (spd * 0.15f * R()) + fwd * (spd * 0.2f * R()),
                            startSize = R(0.12f, 0.34f), startLifetime = R(0.9f, 1.8f), startColor = new Color(1, 1, 1, R(0.08f, 0.2f))
                        };
                        _mist.Emit(ep, 1);
                    }
                }
            }
            // share the water's tone-map / exposure uniforms with the sheet material
            foreach (var m in new[] { _mFoam, _mDrops, _mMist })
            {
                m.SetFloat(BowSheetIds.uTM, Shader.GetGlobalFloat(BowSheetIds.uTM));
                m.SetFloat(BowSheetIds.uAtmExposure, Shader.GetGlobalFloat(BowSheetIds.uAtmExposure));
            }
        }

        public void Dispose()
        {
            if (_root != null) Object.Destroy(_root);
            if (_mFoam != null) Object.Destroy(_mFoam);
            if (_mDrops != null) Object.Destroy(_mDrops);
            if (_mMist != null) Object.Destroy(_mMist);
        }
    }
}
