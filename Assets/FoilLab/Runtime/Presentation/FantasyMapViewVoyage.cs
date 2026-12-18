// FantasyMapViewVoyage.cs — the Dreaming River (src/maps/fantasy/runtime.js startVoyage / carry / steer / cameraFP, voyage.js) on FantasyMapView.
// One endless river through all ten worlds: reach k of FantasyVoyage shows biome Order[k mod 10]. The raft is carried down the predetermined, winding path
// (carry), the Hobie sim only mirrors its position (it is pinned to the path before and after every step, so the trail, particles and wind read the river);
// the helm has nothing to steer (steer). You ride the raft in first person: drag to look, WASD / arrows to walk the deck (cameraFP).
// Differences from the web: ONE world is alive at a time and is swapped inside the mist of the reach boundary (the web keeps two crossfading, with a glowing
// seam, and builds all ten up front); the water is flat at the raft and the world rides up and down round it (tile y); set pieces, waterworks, cloud-sea billows and gorges are in (FantasySetpieces, FantasyWaterworks, FantasyGorge, FantasyMapViewSetpieces) and the
// psychedelic trip pass (FantasyTripFeature) are in. The channel parting of instanced props (uRiv*) and the per-reach z offset are the web's.
using System;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace FoilLab
{
    /// <summary>Runs after CameraRig (50): puts the camera on the raft's deck.</summary>
    [DefaultExecutionOrder(60)]
    public sealed class FantasyVoyageCamera : MonoBehaviour
    {
        public FantasyMapView View;
        void LateUpdate() { if (View != null) View.VoyageCamera(); }
    }

    public sealed partial class FantasyMapView
    {
        const float DeckLen = 6.6f, DeckBeam = 4.8f, DeckY = 0.95f, WalkX = 2.9f, WalkZ = 2.0f, WalkSpeed = 2.2f, WalkEye = 1.62f;   // raft.js DECK / WALK
        bool _voy, _voyInit; double _rx; int _reach = int.MinValue, _hudReach = int.MinValue; float _vt;
        GameObject _raft; Material[] _raftMats = new Material[0];
        float _lookYaw, _lookPitch, _wpx, _wpz, _wwx, _wwz, _bob;
        FantasyVoyageCamera _vcam;
        Camera _voyageMainCam;
        FoilSim _voyageUndoSim;
        string _hud = "", _hudFeat;
        GUIStyle _voyageStyle;
        readonly System.Collections.Generic.List<Renderer> _hiddenBoat = new System.Collections.Generic.List<Renderer>();

        /// <summary>HasMap for the menu: the river needs all ten worlds.</summary>
        bool HasVoyage() { foreach (var id in FantasyVoyage.Order) if (FindAssets(id) == null) return false; return true; }
        /// <summary>The Dreaming River is running (FoilLabMenu hides the lake-only controls then).</summary>
        public bool IsVoyage => _voy;
        public double VoyageX => _rx;
        public string VoyageStatus => _hud;

        void StartVoyage()
        {
            _voy = true; _rx = FantasyVoyage.StartX; _reach = int.MinValue; _hudReach = int.MinValue;
            BuildRaft();
            HideBoat();
            if (runner != null) runner.Rebuilt += HideBoat;
            _vcam = gameObject.AddComponent<FantasyVoyageCamera>(); _vcam.View = this;
            Shader.SetGlobalVector(FantasyMapViewIds.uSeam, new Vector4(0, 0, 1, 0));   // no seam: one world at a time
        }

        void VoyageCleanup()
        {
            if (runner != null) runner.Rebuilt -= HideBoat;
            SpCleanup(); FantasyTrip.Active = false;
            foreach (var r in _hiddenBoat) if (r != null) r.enabled = true;
            _hiddenBoat.Clear();
            if (_raft != null) Destroy(_raft);
            foreach (var m in _raftMats) if (m != null) Destroy(m);
            Shader.SetGlobalFloat(FantasyMapViewIds.uTileZ, 0); Shader.SetGlobalFloat(FantasyMapViewIds.uTileY, 0); Shader.SetGlobalFloat(FantasyMapViewIds.uWaterY, 0);
            Shader.SetGlobalVector(FantasyMapViewIds.uRivO, Vector4.zero);
        }

        // ---- carry / steer: the raft follows the predetermined path; the sim is pinned to it ----
        void Pin(FoilSim sim)
        {
            var st = sim.St;
            st.Px = _rx; st.Pz = FantasyVoyage.RiverZ(_rx); st.U = FantasyVoyage.Paused ? 0 : FantasyVoyage.RaftSpeed(_rx);
            st.Psi = FantasyVoyage.HeadingAt(_rx); st.PsiTarget = st.Psi;   // steer(): nothing to steer, the river has the helm
        }
        void UndoVoyageWind() { UndoWind(); if (_voyageUndoSim != null) Pin(_voyageUndoSim); }
        Action VoyageWindBegin(FoilSim sim, float dt)
        {
            if (sim == null || !_voy) return null;
            if (!FantasyVoyage.Paused) _rx += FantasyVoyage.RaftSpeed(_rx) * dt;   // carry()
            Pin(sim);
            _voyageUndoSim = sim;
            WindBegin(sim, dt);
            return _voyageUndoFn ??= UndoVoyageWind;
        }

        // ---- per frame: worlds, elevation, mist, the raft ----
        void VoyageTick()
        {
            if (!_voy || runner == null || runner.Sim == null) return;
            if (!_voyInit)
            {
                _voyInit = true;   // app.js: starboard tack, bow downstream (+x), TWA 90
                var p = FantasyVoyage.StartPose();
                runner.ResetInPlace(new ResetOptions { Controls = new ControlPatch { Twa = 90 }, U0 = 3, Px = p.x, Pz = p.z, TackSide = 1 });
            }
            _vt += Time.deltaTime;
            int k = FantasyVoyage.ReachOf(_rx);
            if (k != _reach)
            {
                var a = FindAssets(FantasyVoyage.IdOf(k));
                if (a != null) { LoadMap(a, FantasyVoyage.ZOff(k)); SetRiverGlobals(FantasyVoyage.IdOf(k)); _reach = k; PrefetchMap(FantasyVoyage.IdOf(k + 1)); }
                else { Debug.LogWarning("FantasyMapView: voyage world missing: " + FantasyVoyage.IdOf(k)); _reach = k; }
                HideBoat();
            }
            SpTick();
            _ty = (float)(FantasyVoyage.Level(_reach) - FantasyVoyage.PathY(_rx));   // liftFrame: the world rides up and down round the raft
            var c = FantasyVoyage.CrossingAt(_rx); float mist = (float)c.mist;
            {   // the trip pass (trip.js): strength 0.12 mid-reach .. 1 on a seam; shadows lean to the biome's zenith, highlights to its sun (luminance-normalised, halfway to white, 0.6..1.5)
                Color Norm(Vector4 v) { float l = 0.2126f * v.x + 0.7152f * v.y + 0.0722f * v.z; if (l <= 0f) l = 1f; var q = new Color(v.x / l, v.y / l, v.z / l); q = Color.Lerp(q, Color.white, 0.5f); return new Color(Mathf.Clamp(q.r, 0.6f, 1.5f), Mathf.Clamp(q.g, 0.6f, 1.5f), Mathf.Clamp(q.b, 0.6f, 1.5f)); }
                if (_voyageMainCam == null || !_voyageMainCam.isActiveAndEnabled) _voyageMainCam = viewCamera != null ? viewCamera : Camera.main;
                FantasyTrip.Active = true; FantasyTrip.ViewCamera = _voyageMainCam; FantasyTrip.Amount = (float)c.trip; FantasyTrip.Time = Time.time;
                FantasyTrip.ShadowTint = Norm(Shader.GetGlobalVector(FantasyMapViewIds.uZenith)); FantasyTrip.HighTint = Norm(Shader.GetGlobalVector(FantasyMapViewIds.uSunCol));
            }
            if (_bake != null)
            {   // the mist that hides the swap: the world's fog thickens over the transition scene
                Shader.SetGlobalFloat(FantasyMapViewIds.uFogDen, _fogDen * (1 + 28f * mist));
                if (WantStylized) Shader.SetGlobalVector(FantasyMapViewIds.uFogRange, new Vector4(_fogRange.x, Mathf.Lerp(_fogRange.y, 80f, Mathf.Clamp01(mist * 1.1f)), _fogRange.z, _fogRange.w));
            }
            string feat = FantasyVoyage.FeatureName(_rx);
            if (_reach != _hudReach || !string.Equals(feat, _hudFeat, StringComparison.Ordinal))
            {
                _hudReach = _reach; _hudFeat = feat;
                _hud = $"{FantasyVoyage.BiomeIndex(_reach) + 1}/10 · {FantasyVoyage.ActOf(_reach)} · {MapTitle(FantasyVoyage.IdOf(_reach))}" + (!string.IsNullOrEmpty(feat) ? " · " + feat : "");
            }
        }
        static string MapTitle(string id) { var s = id.Replace('-', ' '); return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s); }

        void SetRiverGlobals(string id)
        {
            var ch = FantasyVoyage.ChannelOf(id);
            Shader.SetGlobalVector(FantasyMapViewIds.uRivA, new Vector4((float)ch.a[0], (float)ch.a[1], (float)ch.a[2], 0));
            Shader.SetGlobalVector(FantasyMapViewIds.uRivK, new Vector4((float)ch.k[0], (float)ch.k[1], (float)ch.k[2], 0));
            Shader.SetGlobalVector(FantasyMapViewIds.uRivP, new Vector4((float)ch.p[0], (float)ch.p[1], (float)ch.p[2], 0));
            Shader.SetGlobalVector(FantasyMapViewIds.uRivO, new Vector4(0, (float)ch.width, 0, 0));   // y: half width, 0 = no parting (tile coordinates: the offset is uTileZ)
        }

        // first person: you ride the raft, not the Hobie
        static readonly Type[] BoatViews = { typeof(ClassBoatView), typeof(GlbBoatView), typeof(BoatRigView), typeof(BoatSailsView), typeof(BoatBakeView), typeof(BoatDebugView) };
        void HideBoat()
        {
            foreach (var t in BoatViews)
                foreach (var o in FindObjectsByType(t, FindObjectsInactive.Include, FindObjectsSortMode.None))
                    foreach (var r in ((Component)o).GetComponentsInChildren<Renderer>(true))
                        if (r != null && r.enabled && !r.transform.IsChildOf(transform) && (_raft == null || !r.transform.IsChildOf(_raft.transform))) { r.enabled = false; _hiddenBoat.Add(r); }
        }

        // ---- the raft (raft.js): two pontoons, a plank deck, rails, a mast with a lantern. Local frame: +x bow, +y up, z across (mirrored: symmetric) ----
        Material RaftMat(Color c, Color? emissive = null)
        {
            var m = new Material(fxShader) { name = "voyage raft" };
            m.SetVector("uColor", new Vector4(c.r, c.g, c.b, 1)); m.SetVector("uColor2", new Vector4(c.r, c.g, c.b, 1));
            var e = emissive ?? c * 0.12f; m.SetVector("uEmissive", new Vector4(e.r, e.g, e.b, 1)); m.SetVector("uEmissive2", new Vector4(e.r, e.g, e.b, 1));   // a faint self-glow keeps it readable on night worlds
            m.SetFloat(FantasyMapViewIds._Feat, 0); m.SetFloat(FantasyMapViewIds._SrcBlend, 1); m.SetFloat(FantasyMapViewIds._DstBlend, 0); m.SetFloat(FantasyMapViewIds._ZWrite, 1); m.SetFloat(FantasyMapViewIds._Cull, 2);
            return m;
        }
        static Color Lin(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f).linear;
        void BuildRaft()
        {
            _raft = new GameObject("VoyageRaft"); _raft.transform.SetParent(transform, false);
            var wood = RaftMat(Lin(0x8a5a34)); var wood2 = RaftMat(Lin(0x6b4426)); var hull = RaftMat(Lin(0x2c3a44)); var rope = RaftMat(Lin(0xc8b08a)); var lamp = RaftMat(Lin(0xffd08a), Lin(0xffb050) * 2.2f);
            _raftMats = new[] { wood, wood2, hull, rope, lamp };
            GameObject Add(PrimitiveType t, Material m, Vector3 pos, Vector3 scale, Vector3? euler = null)
            {
                var g = GameObject.CreatePrimitive(t); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(_raft.transform, false); g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localEulerAngles = euler ?? Vector3.zero;
                var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; g.layer = gameObject.layer; return g;
            }
            foreach (int s in new[] { -1, 1 }) Add(PrimitiveType.Capsule, hull, new Vector3(0, 0.18f, s * (DeckBeam / 2 - 0.45f)), new Vector3(1.1f, (DeckLen + 0.6f + 1.1f) / 2f, 1.1f), new Vector3(0, 0, 90));   // pontoons
            foreach (float x in new[] { -2.6f, 0, 2.6f }) Add(PrimitiveType.Cube, wood2, new Vector3(x, DeckY - 0.32f, 0), new Vector3(0.22f, 0.22f, DeckBeam + 0.2f));   // cross beams
            int n = 11; float pw = DeckLen / n;
            for (int i = 0; i < n; i++) Add(PrimitiveType.Cube, i % 2 == 1 ? wood : wood2, new Vector3(-DeckLen / 2 + pw * (i + 0.5f), DeckY - 0.06f, 0), new Vector3(pw * 0.92f, 0.12f, DeckBeam));   // planks
            foreach (float x in new[] { -DeckLen / 2 + 0.15f, -1.1f, 1.1f, DeckLen / 2 - 0.15f }) foreach (int s in new[] { -1, 1 })
                Add(PrimitiveType.Cylinder, wood2, new Vector3(x, DeckY + 0.4f, s * (DeckBeam / 2 - 0.1f)), new Vector3(0.13f, 0.4f, 0.13f));   // rail posts
            foreach (int s in new[] { -1, 1 }) Add(PrimitiveType.Cylinder, rope, new Vector3(0, DeckY + 0.74f, s * (DeckBeam / 2 - 0.1f)), new Vector3(0.05f, (DeckLen - 0.3f) / 2f, 0.05f), new Vector3(0, 0, 90));
            foreach (int x in new[] { -1, 1 }) Add(PrimitiveType.Cylinder, rope, new Vector3(x * (DeckLen / 2 - 0.15f), DeckY + 0.74f, 0), new Vector3(0.05f, (DeckBeam - 0.2f) / 2f, 0.05f), new Vector3(90, 0, 0));
            Add(PrimitiveType.Cylinder, wood2, new Vector3(-2.2f, DeckY + 1.8f, 0), new Vector3(0.18f, 1.8f, 0.18f));   // mast, aft of centre so the view forward stays open
            Add(PrimitiveType.Sphere, lamp, new Vector3(-2.2f, DeckY + 2.55f, 0), Vector3.one * 0.36f);
        }

        void PoseRaft(out Quaternion qWeb, out Vector3 eyeLocal)
        {
            double x = _rx, v = FantasyVoyage.RaftSpeed(x);
            double yaw = FantasyVoyage.HeadingAt(x) + FantasyVoyage.RaftYaw(x, _vt);
            double pitch = Math.Atan(FantasyVoyage.PathSlope(x)) * 0.9 + 0.025 * Math.Sin(_vt * 1.1);
            double roll = Mathf.Clamp((float)(-FantasyVoyage.RiverCurv(x) * v * v * 0.02), -0.14f, 0.14f) + 0.035 * Math.Sin(_vt * 1.37 + 0.5);
            double heave = 0.1 * Math.Sin(_vt * 1.7) + 0.05 * Math.Sin(_vt * 2.9 + 1);
            _wwx += (_wpx - _wwx) * 0.06f; _wwz += (_wpz - _wwz) * 0.06f;   // your weight: the raft dips toward where you stand
            pitch -= _wwx * 0.014; roll += _wwz * 0.022; heave -= 0.012 * Math.Sqrt(_wwx * _wwx + _wwz * _wwz);
            var st = runner.Sim.St;
            var qu = SimToUnity.BoatRotation(roll, yaw, pitch);
            _raft.transform.SetPositionAndRotation(new Vector3((float)st.Px, (float)heave, (float)-st.Pz), qu);
            qWeb = new Quaternion(-qu.x, -qu.y, qu.z, qu.w);   // back to the web frame for the eye maths
            _yawNow = (float)yaw;
            eyeLocal = new Vector3(_wpx, DeckY + WalkEye + Mathf.Sin(_bob) * 0.035f, -_wpz);
        }
        float _yawNow;

        /// <summary>cameraFP: walk the deck (relative to where you look), then put the camera at your eyes. Called by FantasyVoyageCamera after CameraRig.</summary>
        public void VoyageCamera()
        {
            if (!_voy || !_voyInit || runner == null || runner.Sim == null || viewCamera == null || _raft == null) return;
            float dt = Time.deltaTime;
            var kb = Keyboard.current; var mo = Mouse.current;
            if (mo != null && mo.leftButton.isPressed)
            {
                var d = mo.delta.ReadValue(); float sens = FoilLabSettings.LookSensitivity;
                _lookYaw -= d.x * 0.0045f * sens; _lookPitch = Mathf.Clamp(_lookPitch + d.y * 0.0035f * sens * (FoilLabSettings.InvertY ? -1 : 1), -1.2f, 1.2f);   // (web: pitch − screen dy)
            }
            float f = 0, r = 0;
            if (kb != null) { f = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1 : 0) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1 : 0); r = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1 : 0) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1 : 0); }
            float mag = Mathf.Min(1, Mathf.Sqrt(f * f + r * r));
            if (mag > 0.05f)
            {
                float a = _lookYaw, sp = WalkSpeed * dt / Mathf.Max(1, Mathf.Sqrt(f * f + r * r));
                _wpx = Mathf.Clamp(_wpx + (Mathf.Cos(a) * f + Mathf.Sin(a) * r) * sp, -WalkX, WalkX);
                _wpz = Mathf.Clamp(_wpz + (-Mathf.Sin(a) * f + Mathf.Cos(a) * r) * sp, -WalkZ, WalkZ);
                _bob += dt * 8 * mag;
            }
            PoseRaft(out var qRaft, out var eye);
            var pos = _raft.transform.TransformPoint(eye);
            // eyes move with the raft; pitch and roll at 70% (enough to feel it); camera −z onto the raft's +x, then your look
            var qy = Quaternion.AngleAxis(_yawNow * Mathf.Rad2Deg, Vector3.up);
            var q = Quaternion.Slerp(qy, qRaft, 0.7f);
            q *= Quaternion.AngleAxis((-Mathf.PI / 2 + _lookYaw) * Mathf.Rad2Deg, Vector3.up);
            q *= Quaternion.AngleAxis(_lookPitch * Mathf.Rad2Deg, Vector3.right);
            viewCamera.transform.SetPositionAndRotation(pos, new Quaternion(-q.x, -q.y, q.z, q.w));
            viewCamera.fieldOfView = 75;
        }

        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (!_voy || _hud.Length == 0) return;
            if (_voyageStyle == null)
            {
                _voyageStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 15 };
                _voyageStyle.normal.textColor = new Color(1, 1, 1, 0.85f);
            }
            GUI.Label(new Rect(0, 10, Screen.width, 28), _hud, _voyageStyle);
        }
    }
}
