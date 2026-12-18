// SailLoadDriver.cs — feeds FoilLabSailLoad.hlsl: one per sail. Each frame it turns the sim's apparent wind, sheet angle, load and luff state
// into smoothed amplitudes and running flutter phases, and hands them to the sail's renderers through one MaterialPropertyBlock.
// No materials are made and nothing is allocated per frame.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    /// <summary>How one sail takes the wind. Lengths are metres at the reference wind unless they say chords.</summary>
    [Serializable]
    public sealed class SailLoadTuning
    {
        [Tooltip("Apparent wind (kt) at which the sail is fully loaded: dynamic pressure is normalised to it.")]
        public float refWindKt = 22f;
        [Tooltip("Extra draft the wind blows into the sail, in chords.")]
        public float camber = 0.035f;
        [Tooltip("Where the draft sits along the chord (0.5 = middle, less = forward).")]
        [Range(0.25f, 0.6f)] public float draftPosition = 0.42f;
        [Tooltip("How much a hard sheet flattens that draft (0 none, 1 all of it).")]
        [Range(0f, 1f)] public float sheetFlatten = 0.6f;
        [Tooltip("How far the upper leech twists off to leeward, in chords.")]
        public float twist = 0.06f;
        [Tooltip("Cloth pillowing out between the battens (m). Nothing on a sail without battens.")]
        public float pillow = 0.022f;
        [Tooltip("Slow panel breathing travelling luff to leech (m).")]
        public float pulse = 0.010f;
        [Tooltip("Frequency of that breathing (Hz) in light and in strong wind.")]
        public Vector2 pulseHz = new Vector2(4f, 6f);
        [Tooltip("Leech ripple (m) once the wind is up.")]
        public float ripple = 0.006f;
        [Tooltip("Frequency of the ripple (Hz) in light and in strong wind. A second layer runs 1.29 times faster.")]
        public Vector2 rippleHz = new Vector2(10f, 14f);
        [Tooltip("Wavenumber scale of the ripple along the sail (1 = as the main, lower = fewer, bigger flaps).")]
        public float rippleSpace = 1f;
        [Tooltip("How fast the ripple builds with wind: amplitude follows (wind factor) ^ this (1 = linear, higher = nothing in light air).")]
        public float rippleCurve = 1f;
        [Tooltip("How tightly the ripple keeps to the leech (higher = closer to the edge).")]
        public float leechPower = 5f;
        [Tooltip("Shake of the forward panel when the sail luffs (m).")]
        public float luffFlutter = 0.03f;
        [Tooltip("Depth of the backwinded bubble behind the luff when it luffs, in chords.")]
        public float luffBubble = 0.02f;
        [Tooltip("Fine travelling shimmer in the lighting only (m of relief).")]
        public float micro = 0.0007f;
        [Tooltip("Height fraction above the foot over which the cloth frees itself from the boom (0 = loose foot).")]
        public float footBand = 0.16f;
        [Tooltip("Radius round the clew (in sail fractions) held by the sheet (0 = none).")]
        public float clewPin = 0f;

        public static SailLoadTuning Main() => new SailLoadTuning();
        /// <summary>A battenless jib on a stay: deeper belly set further aft, a luff that bubbles and snaps, a livelier leech.</summary>
        public static SailLoadTuning Jib() => new SailLoadTuning
        {
            camber = 0.05f, draftPosition = 0.47f, sheetFlatten = 0.5f, twist = 0.04f, pillow = 0f, pulse = 0.014f,
            ripple = 0.045f, rippleHz = new Vector2(6f, 2.8f), rippleSpace = 0.45f, rippleCurve = 1.8f, leechPower = 3f, luffFlutter = 0.06f, luffBubble = 0.07f, footBand = 0f, clewPin = 0.12f,
        };
    }

    internal sealed class SailLoadDriver
    {
        public const int ModeMesh = 1, ModeGrid = 2, ModeMeshHem = 3, ModeGridHem = 4;
        static readonly int A = Shader.PropertyToID("_FlSL_A"), B = Shader.PropertyToID("_FlSL_B"), C = Shader.PropertyToID("_FlSL_C"),
            Cp = Shader.PropertyToID("_FlSL_Cp"), D = Shader.PropertyToID("_FlSL_D"), E = Shader.PropertyToID("_FlSL_E"), F = Shader.PropertyToID("_FlSL_F"), Grid = Shader.PropertyToID("_FlSLGrid");

        struct Target { public Renderer R; public float Face; public int Mode; }
        readonly List<Target> _targets = new List<Target>(4);
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        /// <summary>A repaint of this sail (an AI boat's colours): the driver owns the renderers' property block and rewrites it every frame,
        /// so a colour or print set on the renderers from outside would be wiped; it rides in the driver's block instead.</summary>
        public bool Tinted; public Color Tint = Color.white; public Texture TintMap;
        /// <summary>A two-sided livery: a target whose material shows StockB (the far side, mirrored lettering) takes TintMapB.</summary>
        public Texture TintMapB, StockB;
        readonly SailLoadTuning _t; readonly bool _jib; readonly float _battens;
        double _q = -1, _tension, _luff, _env, _pPulse, _pSlow, _pRipA, _pRipB;
        Vector4 _phases;

        /// <summary>Stand-in wind for tuning and captures: while On, the sail is loaded as if in this apparent wind (m/s), luff state (0..1),
        /// load (0..1) and sheet angle (rad), whatever the sim reports.</summary>
        public struct Preview { public bool On; public double Aws, Luff, Load, Angle; }
        public Preview Override;

        public SailLoadDriver(SailLoadTuning tuning, bool jib, float battens) { _t = tuning; _jib = jib; _battens = battens; }

        /// <summary>A renderer this sail draws with: face +1 where its normals are the sail's own, -1 on the reverse face.</summary>
        public void Add(Renderer r, float face, int mode) { if (r != null) _targets.Add(new Target { R = r, Face = face, Mode = mode }); }

        /// <summary>chord: the sail's foot length now (m). lee: which way the sail's own normal faces the lee side, -1..1 (through 0 as the
        /// sail crosses). grid: the rig's surface points for a control-grid sail, else null.</summary>
        public void Update(in SimOutput o, float dt, float chord, float lee, Vector4[] grid)
        {
            var t = _t;
            double aws = o.Aws > 0 ? o.Aws : o.Tws, angle = _jib ? o.JibAngle : o.MainAngle;
            double luffT = SailLoadMath.Clamp01(_jib ? o.JibLuff : o.MainLuff), load = SailLoadMath.Clamp01(_jib ? o.JibLoad : o.MainLoad);
            if (Override.On) { aws = Override.Aws; angle = Override.Angle; luffT = SailLoadMath.Clamp01(Override.Luff); load = SailLoadMath.Clamp01(Override.Load); }
            double awsKt = aws / SailLoadMath.KT, qT = SailLoadMath.Q01(aws, t.refWindKt), tenT = SailLoadMath.Tension(angle);
            double envT = _jib ? 1 : SailLoadMath.TackEnvelope(angle);   // the jib's lee sign already passes through zero
            if (_q < 0) { _q = qT; _tension = tenT; _luff = luffT; _env = envT; }
            else
            {
                _q = SailLoadMath.Follow(_q, qT, dt, 0.18, 0.45);           // a gust loads the sail quicker than a lull lets it go
                _tension = SailLoadMath.Follow(_tension, tenT, dt, 0.3, 0.3);
                _luff = SailLoadMath.Follow(_luff, luffT, dt, 0.12, 0.35);
                _env = SailLoadMath.Follow(_env, envT, dt, 0.25, 0.08);
            }
            double ripHz = SailLoadMath.BandHz(aws, 8, 24, t.rippleHz.x, t.rippleHz.y);
            _pPulse = SailLoadMath.Advance(_pPulse, SailLoadMath.BandHz(aws, 8, 24, t.pulseHz.x, t.pulseHz.y), dt);
            _pSlow = SailLoadMath.Advance(_pSlow, 0.35, dt);
            _pRipA = SailLoadMath.Advance(_pRipA, ripHz, dt);
            _pRipB = SailLoadMath.Advance(_pRipB, ripHz * 1.29, dt);

            double furl = _jib ? SailLoadMath.Smooth01(o.JibFurl * 2) : 1, env = _env * furl;
            double drive = _q * (0.35 + 0.65 * load) * (1 - 0.8 * _luff) * env;   // what actually fills the cloth
            double breeze = SailLoadMath.Smooth01(awsKt / 8), blow = SailLoadMath.Smooth01((awsKt - 8) / 14);
            float camber = (float)(t.camber * chord * drive * (1 - t.sheetFlatten * _tension));
            float twist = (float)(t.twist * chord * _q * env * (0.3 + 0.7 * (1 - _tension)));
            float draftPow = (float)(Math.Log(0.5) / Math.Log(Mathf.Clamp(t.draftPosition, 0.25f, 0.6f)));
            float slack = _jib ? 0f : (float)(SailShake.Slack(o.Tws) * 0.4 * chord * env);   // the jib's rig sags its own cloth

            _mpb.SetVector(B, new Vector4(camber, draftPow, twist, (float)(t.pillow * drive)));
            var phases = new Vector4((float)_pPulse, (float)_pSlow, (float)_pRipA, (float)_pRipB);
            _mpb.SetVector(Cp, dt > 0f ? _phases : phases); _mpb.SetVector(C, phases); _phases = phases;
            _mpb.SetVector(D, new Vector4((float)(t.pulse * _q * env * (0.5 + 0.5 * load)), (float)(t.ripple * Math.Pow(blow, Math.Max(t.rippleCurve, 0.1f)) * env * (1 + 1.5 * _luff)),
                (float)(t.luffFlutter * _luff * breeze * env), (float)(t.luffBubble * chord * _luff * breeze * env)));
            _mpb.SetVector(E, new Vector4(_battens, t.footBand, Mathf.Max(t.leechPower, 0.5f), (float)(t.micro * _q * env)));
            _mpb.SetVector(F, new Vector4(t.clewPin, (float)_luff, Mathf.Max(t.rippleSpace, 0.05f), 0f));
            if (grid != null) _mpb.SetVectorArray(Grid, grid);
            if (Tinted) _mpb.SetColor("_BaseColor", Tint);
            for (int i = 0; i < _targets.Count; i++)
            {
                var tg = _targets[i]; if (tg.R == null) continue;
                if (Tinted && TintMap != null)
                {
                    var sm = tg.R.sharedMaterial;
                    bool far = TintMapB != null && StockB != null && sm != null && sm.HasProperty("_BaseMap") && sm.GetTexture("_BaseMap") == StockB;
                    _mpb.SetTexture("_BaseMap", far ? TintMapB : TintMap);
                }
                _mpb.SetVector(A, new Vector4(tg.Mode, tg.Face, lee, slack));
                tg.R.SetPropertyBlock(_mpb);
            }
        }
    }
}
