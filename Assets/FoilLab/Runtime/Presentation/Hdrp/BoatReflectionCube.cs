// BoatReflectionCube.cs — what the hull, deck and foils reflect besides the sky. The boat shaders sample the sky only (HDRP's sky
// texture or _FlSpecCube), so other boats and the shore never showed in them. This renders a small cube around the boat, one face
// per frame, of everything solid except the boat itself (the main camera's layers without the water / sky layer), cleared to alpha 0 so alpha is
// coverage. FoilLabHDRP.hlsl's GlossyEnvironmentReflection lays it over the sky reflection: sky*(1-a) + cube.rgb (premultiplied by
// the mip filtering). No screen-space tracing, so nothing smears or ghosts; it is a cheap local probe. Rendered at a fixed exposure
// (the same far-away Fixed-exposure volume trick as the planar mirror) and rescaled to the live exposure in the shader.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class BoatReflectionCube
    {
        public const int Size = 128;
        public static int ExcludeLayer = -1;   // set by PlanarAndRefraction: the water / sky layer
        static readonly int CubeId = Shader.PropertyToID("_FlBoatCube"), OnId = Shader.PropertyToID("_FlBoatCubeOn"), ExpId = Shader.PropertyToID("_FlBoatCubeExposure");
        static readonly Vector3[] FaceFwd = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] FaceUp = { Vector3.down, Vector3.down, Vector3.forward, Vector3.back, Vector3.down, Vector3.down };

        static Camera _cam; static HDAdditionalCameraData _hd;
        static RenderTexture _cube, _face;
        static GameObject _expGo; static Exposure _expFixed; static VolumeProfile _expProf;
        static Renderer[] _boat; static int _core, _nextScan, _faceIdx; static Vector3 _center; static bool _have, _rendering;
        static readonly RenderPipeline.StandardRequest Req = new RenderPipeline.StandardRequest();

        public static void Tick()
        {
            var main = Camera.main;
            if (main == null || !PlanarAndRefractionActive()) { Shader.SetGlobalFloat(OnId, 0f); return; }
            if (Time.frameCount >= _nextScan) { Scan(main); _nextScan = Time.frameCount + 120; }
            if (!_have || !TrackCenter()) { Shader.SetGlobalFloat(OnId, 0f); return; }
            Ensure();
            if (_rendering || (Time.frameCount & 1) == 1) return;   // one face every 2nd frame: a full HDRP camera render is several ms of CPU
            _cam.transform.SetPositionAndRotation(_center, Quaternion.LookRotation(FaceFwd[_faceIdx], -FaceUp[_faceIdx]));
            _cam.cullingMask = main.cullingMask & ~(ExcludeLayer >= 0 ? 1 << ExcludeLayer : 0);
            FixExposure();
            _rendering = true;
            FoilLabPipelineGlobals.BeginCapture(_hd);
            // the boat's own parts stay out of its cube: seen from one point inside it they came back as a parallax-wrong sail and
            // hull image that slid and morphed over the gelcoat as the boat moved, heeled and the faces updated one per frame
            for (int i = 0; i < _boat.Length; i++) if (_boat[i] != null) _boat[i].forceRenderingOff = true;
            try
            {
                Req.destination = _face;
                if (RenderPipeline.SupportsRenderRequest(_cam, Req)) RenderPipeline.SubmitRenderRequest(_cam, Req);
                Graphics.CopyTexture(_face, 0, 0, _cube, _faceIdx, 0);
            }
            finally
            {
                for (int i = 0; i < _boat.Length; i++) if (_boat[i] != null) _boat[i].forceRenderingOff = false;
                _rendering = false; FoilLabPipelineGlobals.EndCapture();
            }
            if (++_faceIdx >= 6) { _faceIdx = 0; _cube.GenerateMips(); }
            Shader.SetGlobalTexture(CubeId, _cube);
            Shader.SetGlobalFloat(OnId, 1f);
        }

        static bool PlanarAndRefractionActive() => true;

        // the nearest boat: renderers on BoatLit / BoatSail materials near the camera, rescanned now and then; the cube sits at their bounds centre
        static Shader _litSh, _sailSh;
        static readonly System.Collections.Generic.List<Renderer> Found = new System.Collections.Generic.List<Renderer>();
        static void Scan(Camera main)
        {
            if (_litSh == null) _litSh = Shader.Find("FoilLab/BoatLit");
            if (_sailSh == null) _sailSh = Shader.Find("FoilLab/BoatSail");
            // every renderer type, not only MeshRenderer: the first-person arms and crew (SkinnedMeshRenderer) and the tiller rope and
            // trapeze wires (LineRenderer) sit ~1 m from the capture point and came back as a huge smear over the gelcoat
            var all = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            Bounds b = default; bool any = false; float best = 60f;
            var cp = main.transform.position;
            Found.Clear();
            foreach (var r in all)
            {
                if (r.forceRenderingOff || !IsBoatPart(r)) continue;
                if (Vector3.Distance(r.bounds.center, cp) > best) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                Found.Add(r);
            }
            _have = any && b.size.magnitude < 40f;   // one boat, not a fleet spread over the lake
            if (_have)
            {   // then anything else inside the boat's own box, whatever its shader (sails, lines, fittings, crew on other shaders): seen from the
                // capture point inside the boat it can only come back parallax-wrong, as ghosts smeared over the hulls and trampoline.
                // Size-capped so a pier, the terrain or the sea that merely overlaps the box still reflects.
                var box = b; box.Expand(1f); float cap = b.size.magnitude * 1.25f;
                int n = Found.Count; _core = n;
                foreach (var r in all)
                {
                    if (r.forceRenderingOff || r is ParticleSystemRenderer) continue;
                    var rb = r.bounds;
                    if (!box.Contains(rb.center) || rb.size.magnitude > cap || Found.IndexOf(r, 0, n) >= 0) continue;
                    Found.Add(r);
                }
            }
            if (!_have) _core = 0;
            _boat = _have ? Found.ToArray() : System.Array.Empty<Renderer>();
        }

        // any slot on BoatLit / BoatSail (a multi-material GLB part can carry the boat shader past slot 0); compared by reference:
        // shader.name allocated a string per renderer (~4,600 in San Diego)
        static readonly System.Collections.Generic.List<Material> Mats = new System.Collections.Generic.List<Material>();
        static bool IsBoatPart(Renderer r)
        {
            if (r is ParticleSystemRenderer) return false;
            r.GetSharedMaterials(Mats);
            for (int i = 0; i < Mats.Count; i++)
            {
                var m = Mats[i];
                if (m == null) continue;
                var sh = m.shader;
                if (sh != null && (sh == _litSh || sh == _sailSh)) return true;
            }
            return false;
        }

        // follow the boat every frame (a scan every 120 frames left the capture point metres astern at speed, then jumped)
        static bool TrackCenter()
        {
            Bounds b = default; bool any = false;
            for (int i = 0; i < _core && i < _boat.Length; i++)   // the boat-shader parts only: what else shares its box doesn't move the capture point
            {
                var r = _boat[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (any) _center = b.center;
            return any;
        }

        static void Ensure()
        {
            if (_cube == null)
            {
                _cube = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBHalf) { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, name = "FoilLab Boat Reflection Cube", hideFlags = HideFlags.HideAndDontSave };
                _cube.Create();
                _face = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGBHalf) { name = "FoilLab Boat Reflection Face", hideFlags = HideFlags.HideAndDontSave };
                _face.Create();
            }
            if (_cam == null)
            {
                var go = new GameObject("FoilLab Boat Reflection Camera") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                _cam = go.AddComponent<Camera>();
                _cam.enabled = false; _cam.fieldOfView = 90; _cam.aspect = 1; _cam.nearClipPlane = 0.3f; _cam.farClipPlane = 400f;
                _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = new Color(0, 0, 0, 0);
                _cam.allowHDR = true; _cam.allowMSAA = false;
                _hd = go.AddComponent<HDAdditionalCameraData>();
                _hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                _hd.backgroundColorHDR = new Color(0, 0, 0, 0);
                HdrpCameraSetup.StripForCapture(_hd);
            }
        }

        static void FixExposure()
        {
            float ce = FoilLabPipelineGlobals.CaptureExposure; int mask = FoilLabPipelineGlobals.CaptureVolumeMask;
            if (!FoilLabPipelineGlobals.PhysicalOverride || ce <= 0f || mask == 0) { Shader.SetGlobalFloat(ExpId, 0f); if (_expGo != null) _expGo.SetActive(false); return; }
            if (_expGo == null)
            {
                _expGo = new GameObject("FoilLab Boat Cube Exposure") { hideFlags = HideFlags.HideAndDontSave };
                _expGo.transform.position = new Vector3(0f, -91000f, 0f);
                var box = _expGo.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = Vector3.one * 100f;
                var vol = _expGo.AddComponent<Volume>(); vol.isGlobal = false; vol.priority = 1000f; vol.weight = 1f; vol.blendDistance = 0f;
                _expProf = ScriptableObject.CreateInstance<VolumeProfile>(); _expProf.hideFlags = HideFlags.HideAndDontSave;
                _expFixed = _expProf.Add<Exposure>(true); _expFixed.mode.Override(ExposureMode.Fixed);
                vol.sharedProfile = _expProf;
                var anchor = new GameObject("anchor") { hideFlags = HideFlags.HideAndDontSave };
                anchor.transform.SetParent(_expGo.transform, false);
                _hd.volumeAnchorOverride = anchor.transform;
            }
            _expGo.SetActive(true);
            int layer = 0; while (layer < 31 && (mask & (1 << layer)) == 0) layer++;
            _expGo.layer = layer;
            _expFixed.fixedExposure.Override(-Mathf.Log(ce * 1.2f, 2f));
            Shader.SetGlobalFloat(ExpId, ce);
        }
    }
}
