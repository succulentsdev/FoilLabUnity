// BoatShowroomController.cs - the live 3D stage behind the main menu: the selected boat floating on water with a
// gentle swell bob, a slow auto-orbiting camera the player can grab and drag, slide-through boat changes, and a
// conditions preview (sun angle / colour / ambient / water tint / wave amplitude) driven by the menu.
//
// Put it on an empty "Showroom" object in the MainMenu scene and assign the camera, sun and (optionally) a water
// renderer. Everything else is optional; missing pieces are generated or skipped.
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSim.UI
{
    [DisallowMultipleComponent]
    public sealed class BoatShowroomController : MonoBehaviour, IShowroom
    {
        [Header("Scene refs")]
        [SerializeField] Camera showroomCamera;
        [Tooltip("The scene's directional light. Rotated / tinted by Time of Day.")]
        [SerializeField] Light sun;
        [Tooltip("Optional. Your water plane. Empty = a plain placeholder plane is generated.")]
        [SerializeField] Renderer waterRenderer;
        [Tooltip("Float property on the water material that scales wave height. Skipped if missing.")]
        [SerializeField] string waveHeightProperty = "_WaveHeight";
        [Tooltip("Colour property on the water material. Skipped if missing.")]
        [SerializeField] string waterColorProperty = "_BaseColor";

        [Header("Orbit camera")]
        [SerializeField] float autoOrbitDegPerSec = 7f;
        [SerializeField] float dragSensitivity = 0.22f;
        [SerializeField] Vector2 pitchRange = new Vector2(3f, 38f);
        [SerializeField] float startPitch = 12f;
        [SerializeField] Vector2 zoomRange = new Vector2(0.6f, 1.6f);
        [Tooltip("Seconds after the last drag before the auto orbit eases back in.")]
        [SerializeField] float resumeAutoAfter = 2.5f;

        [Header("Transitions")]
        [SerializeField] float slideDistance = 18f;
        [SerializeField] float slideOutSeconds = 0.35f;
        [SerializeField] float slideInSeconds = 0.75f;

        [Header("Lighting preview")]
        [SerializeField] bool driveAmbient = true;
        [SerializeField] bool driveCameraBackground = true;
        [SerializeField] float noonSunIntensity = 1.3f;

        public bool SupportsTimeOfDay => true;
        public BoatProfileSO CurrentBoat { get; private set; }
        public event Action<BoatProfileSO> BoatShown;

        // orbit state
        float _yaw = 35f, _pitch, _yawVel, _autoWeight = 1f, _lastDragTime = -99f, _zoom = 1f, _zoomTarget = 1f;
        float _distance = 9f, _targetHeight = 1.2f, _frameShift;
        bool _dragging;

        // stage
        Transform _stage, _slot;          // _slot = current boat holder (moved for slide transitions)
        Transform _bobRoot;
        BoatProfileSO _boatForBob;
        float _bobT, _wave = 0.4f;
        float _waveSmoothed = 0.4f;
        SailingConditions _cond = SailingConditions.Default;
        Color _venueSky = new Color(0.45f, 0.65f, 0.85f), _venueWater = new Color(0.05f, 0.28f, 0.38f);
        bool _hasVenue;
        Material _waterMat;
        int _wavePropId, _waterColId;

        void Awake()
        {
            if (showroomCamera == null) showroomCamera = Camera.main;
            _pitch = startPitch;
            _stage = new GameObject("ShowroomStage").transform; _stage.SetParent(transform, false);
            _wavePropId = Shader.PropertyToID(waveHeightProperty);
            _waterColId = Shader.PropertyToID(waterColorProperty);
            if (waterRenderer == null) waterRenderer = BuildFallbackWater();
            if (waterRenderer != null) _waterMat = waterRenderer.material;
            if (sun != null) RenderSettings.sun = sun;
        }

        // ------------------------------------------------------------------ public API
        /// <summary>Show a boat. direction +1 = slides in from the right (next), -1 from the left (previous).</summary>
        public void ShowBoat(BoatProfileSO boat, int direction = 1, bool instant = false)
        {
            if (boat == null || boat == CurrentBoat && _slot != null) return;
            CurrentBoat = boat;

            // outgoing
            var old = _slot;
            if (old != null)
            {
                Vector3 axis = SlideAxis() * -direction;
                Vector3 from = old.position;
                if (instant) Destroy(old.gameObject);
                else UIAnimator.Value(this, UIAnimator.ChUser + 1, 0f, 1f, slideOutSeconds, k =>
                {
                    if (old != null) old.position = from + axis * (slideDistance * k);
                }, UIAnimator.EaseIn, () => { if (old != null) Destroy(old.gameObject); });
            }

            // incoming
            _slot = new GameObject("Slot_" + boat.DisplayName).transform; _slot.SetParent(_stage, false);
            _bobRoot = new GameObject("Bob").transform; _bobRoot.SetParent(_slot, false);
            var model = BuildModel(boat); model.SetParent(_bobRoot, false);
            model.localScale = Vector3.one * boat.modelScale;
            model.localPosition = boat.modelOffset; model.localEulerAngles = boat.modelEuler;
            _boatForBob = boat;

            var slot = _slot;
            Vector3 inAxis = SlideAxis() * direction;
            if (instant || old == null) { slot.localPosition = Vector3.zero; _distance = boat.cameraDistance; _targetHeight = boat.cameraTargetHeight; }
            else
            {
                float yaw0 = 28f * direction;
                slot.position = _stage.position + inAxis * slideDistance;
                UIAnimator.Value(slot, UIAnimator.ChSlide, 0f, 1f, slideInSeconds, k =>
                {
                    slot.position = _stage.position + inAxis * (slideDistance * (1f - k));
                    slot.localRotation = Quaternion.Euler(0, yaw0 * (1f - k), 0);
                }, UIAnimator.EaseOut, null, slideOutSeconds * 0.45f);
            }
            // dolly the camera to the new boat's framing
            float d0 = _distance, h0 = _targetHeight;
            if (!instant && old != null)
                UIAnimator.Value(this, UIAnimator.ChUser + 2, 0f, 1f, 0.9f, k =>
                {
                    _distance = Mathf.Lerp(d0, boat.cameraDistance, k);
                    _targetHeight = Mathf.Lerp(h0, boat.cameraTargetHeight, k);
                }, UIAnimator.EaseInOut);
            BoatShown?.Invoke(boat);
        }

        /// <summary>Apply wind / waves / time of day to the stage. Cheap; safe to call every slider tick.</summary>
        public void ApplyConditions(SailingConditions c)
        {
            _cond = c; _wave = c.waveHeightM;
            Shader.SetGlobalVector("_SailingWind", new Vector4(
                Mathf.Sin(c.windDirectionDeg * Mathf.Deg2Rad), Mathf.Cos(c.windDirectionDeg * Mathf.Deg2Rad), c.windKnots, c.waveHeightM));
            ApplyLighting();
        }

        public void ApplyVenue(VenueProfileSO v)
        {
            _hasVenue = v != null;
            if (v != null) { _venueSky = v.skyColor; _venueWater = v.waterColor; }
            ApplyLighting();
        }

        /// <summary>Shift the framing sideways so the boat sits in the free half of the screen. -1 = boat to the right, +1 = to the left.</summary>
        public void SetFraming(float target, float seconds = 0.7f)
        {
            float from = _frameShift;
            UIAnimator.Value(this, UIAnimator.ChUser + 3, from, target, seconds, v => _frameShift = v, UIAnimator.EaseInOut);
        }

        public void CycleOrbitNow() { _lastDragTime = -99f; }

        // ------------------------------------------------------------------ update
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            HandleInput(dt);
            if (_boatForBob != null && _bobRoot != null)
            {
                _bobT += dt;
                _waveSmoothed = Mathf.Lerp(_waveSmoothed, _wave, 1f - Mathf.Exp(-3f * dt));
                float k = Mathf.Lerp(0.55f, 2.6f, Mathf.Clamp01(_waveSmoothed / 2f));
                var b = _boatForBob; float t = _bobT * b.bobSpeed;
                _bobRoot.localPosition = new Vector3(0, Mathf.Sin(t * Mathf.PI * 2f * 0.5f) * b.bobAmplitude * k, 0);
                _bobRoot.localRotation = Quaternion.Euler(
                    Mathf.Sin(t * 2.4f + 1.3f) * b.pitchAmplitudeDeg * k, 0, Mathf.Sin(t * 1.9f) * b.rollAmplitudeDeg * k);
            }
        }

        void LateUpdate()
        {
            if (showroomCamera == null) return;
            _zoom = Mathf.Lerp(_zoom, _zoomTarget, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
            Vector3 pivot = _stage.position + Vector3.up * _targetHeight;
            var rot = Quaternion.Euler(_pitch, _yaw, 0);
            float dist = _distance * _zoom;
            var tr = showroomCamera.transform;
            tr.rotation = rot;
            tr.position = pivot - rot * Vector3.forward * dist + tr.right * (_frameShift * dist * 0.32f);
        }

        void HandleInput(float dt)
        {
            if (UIInput.PointerPressedThisFrame && !UIInput.PointerOverUI) _dragging = true;
            if (!UIInput.PointerHeld) _dragging = false;

            float sens = dragSensitivity * SailingSettings.CameraSensitivity;
            if (_dragging)
            {
                Vector2 d = UIInput.PointerDelta;
                _yawVel = d.x * sens / Mathf.Max(dt, 0.001f) * 0.5f;
                _yaw += d.x * sens; _pitch = Mathf.Clamp(_pitch - d.y * sens, pitchRange.x, pitchRange.y);
                _lastDragTime = Time.unscaledTime; _autoWeight = 0f;
            }
            else
            {
                _yaw += _yawVel * dt; _yawVel *= Mathf.Exp(-3.5f * dt);                      // fling inertia
                if (Time.unscaledTime - _lastDragTime > resumeAutoAfter) _autoWeight = Mathf.MoveTowards(_autoWeight, 1f, dt * 0.5f);
                _yaw += autoOrbitDegPerSec * _autoWeight * dt;
            }
            float scroll = UIInput.Scroll;
            if (Mathf.Abs(scroll) > 0.01f && !UIInput.PointerOverUI)
                _zoomTarget = Mathf.Clamp(_zoomTarget - Mathf.Sign(scroll) * 0.08f, zoomRange.x, zoomRange.y);
        }

        // ------------------------------------------------------------------ helpers
        Vector3 SlideAxis()
        {
            if (showroomCamera == null) return Vector3.right;
            var r = Vector3.ProjectOnPlane(showroomCamera.transform.right, Vector3.up);
            return r.sqrMagnitude < 1e-4f ? Vector3.right : r.normalized;
        }

        static Transform BuildModel(BoatProfileSO boat)
        {
            if (boat.showroomPrefab != null) return Instantiate(boat.showroomPrefab).transform;
            // placeholder hull + mast + sail so the stage is never empty
            var root = new GameObject("Placeholder").transform;
            Color c = boat.HasAccent ? boat.accentOverride : UIKit.Accent;
            Prim(PrimitiveType.Capsule, root, "Hull", new Vector3(0, 0.25f, 0), new Vector3(0.9f, 2.4f, 0.9f), new Vector3(0, 0, 90), new Color(0.92f, 0.94f, 0.97f));
            Prim(PrimitiveType.Cylinder, root, "Mast", new Vector3(0.4f, 3.2f, 0), new Vector3(0.08f, 3f, 0.08f), Vector3.zero, new Color(0.2f, 0.22f, 0.25f));
            Prim(PrimitiveType.Cube, root, "Sail", new Vector3(-0.1f, 3.4f, 0), new Vector3(2.4f, 5.2f, 0.04f), new Vector3(0, 0, 6), c);
            return root;
        }

        static void Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Vector3 euler, Color color)
        {
            var go = GameObject.CreatePrimitive(type); go.name = name;
            var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localEulerAngles = euler;
            go.GetComponent<Renderer>().material.color = color;
        }

        Renderer BuildFallbackWater()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane); go.name = "ShowroomWater (placeholder)";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false); go.transform.localScale = new Vector3(120, 1, 120);
            var r = go.GetComponent<Renderer>();
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (sh != null) { r.material = new Material(sh); r.material.SetFloat("_Smoothness", 0.9f); }
            return r;
        }

        void ApplyLighting()
        {
            float tod = _cond.timeOfDay;
            float elev = 78f * Mathf.Sin((tod - 6f) / 12f * Mathf.PI);          // sunrise 06:00, noon 12:00 (78 deg), sunset 18:00
            float az = Mathf.Repeat(90f + (tod - 6f) / 12f * 180f, 360f);        // east -> south -> west
            float day = Mathf.InverseLerp(-4f, 14f, elev);                       // 0 night .. 1 full day
            float high = Mathf.InverseLerp(2f, 40f, elev);
            Color warm = new Color(1f, 0.58f, 0.32f), white = new Color(1f, 0.96f, 0.88f);
            Color sunCol = Color.Lerp(warm, white, high);

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(Mathf.Max(elev, 1.5f), az, 0);
                sun.color = sunCol; sun.intensity = noonSunIntensity * Mathf.SmoothStep(0, 1, day);
            }
            Color night = new Color(0.03f, 0.05f, 0.11f);
            Color skyDay = _hasVenue ? _venueSky : new Color(0.45f, 0.65f, 0.85f);
            Color dusk = Color.Lerp(new Color(0.95f, 0.45f, 0.30f), skyDay, high);
            Color sky = Color.Lerp(night, Color.Lerp(dusk, skyDay, high), day);
            if (driveAmbient)
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.Lerp(night * 1.3f, Color.Lerp(sky, Color.white, 0.25f) * 0.9f, day);
            }
            if (driveCameraBackground && showroomCamera != null && showroomCamera.clearFlags == CameraClearFlags.SolidColor)
                showroomCamera.backgroundColor = sky;
            if (driveCameraBackground && RenderSettings.fog) RenderSettings.fogColor = sky;
            if (_waterMat != null)
            {
                if (_waterMat.HasProperty(_wavePropId)) _waterMat.SetFloat(_wavePropId, Mathf.Max(0.02f, _cond.waveHeightM));
                Color w = _hasVenue ? _venueWater : new Color(0.05f, 0.28f, 0.38f);
                if (_waterMat.HasProperty(_waterColId)) _waterMat.SetColor(_waterColId, Color.Lerp(w * 0.25f, w, Mathf.Lerp(0.35f, 1f, day)));
            }
        }

        void OnDestroy() { if (_waterMat != null) Destroy(_waterMat); }
    }
}
