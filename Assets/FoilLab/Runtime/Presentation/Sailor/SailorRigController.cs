// SailorRigController.cs — the rigged Humanoid sailor (Resources/Sailor/SailorRig, built from Art/Characters/Sailor/SK_Sailor.fbx)
// posed procedurally on boats with a SailorBoatProfile (Hobie 16, Corsair F-27). Runs in LateUpdate after the boat views
// (ClassBoatView, GlbHardwareDriver, CatamaranCrewController) on the same interpolated pose, so the sailor never swims against the hull.
//   Stances: seated / hiking / trapeze weights damped (1 - exp(-k·dt)) from the sim's crew stance; the body frame, hips and feet blend.
//   Side swaps: the hip target slides across in the boat frame with the same damping and the torso ducks under the boom mid-crossing.
//   IK: two-bone legs to the sole / rail, helm hand on the tiller extension (the glb's extension is swung about its joint to meet the
//       hand, so steering pushes and pulls the arm), sheet hand toward the traveller block with a rope line into the fist.
//   Life: head looks at the luff and into turns, breathing, wave-balance knee flex on the wire.
// Reads the sim (Out, Ctl, CatamaranCrewModel); writes nothing back. No allocations per frame once a boat's nodes are bound.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(120)]   // after the boat views (0), CameraRig (50) and FirstPersonSailorCamera (60)
    public sealed class SailorRigController : MonoBehaviour
    {
        public const string ResourcePath = "Sailor/SailorRig";
        public static SailorRigController ActiveInstance { get; private set; }
        /// <summary>True while the rigged sailor stands in for the crew on the current boat (the primitive figures stand down).</summary>
        public static bool DrawsCrew => ActiveInstance != null && ActiveInstance._drawing;

        [SerializeField] SimRunner runner;
        [Header("Damping (1/s)")]
        [SerializeField] float stanceK = 3.5f;
        [SerializeField] float hipK = 7f;
        [SerializeField] float frameK = 6f;
        [SerializeField] float gripK = 14f;
        [Header("Life")]
        [SerializeField] float breathDeg = 1.2f;
        [SerializeField] float headLookWeight = 0.85f;
        [SerializeField] float maxHeadYaw = 70f;

        // rig
        Transform _rig, _root, _hips, _spine, _chest, _neck, _head;
        readonly Transform[] _ul = new Transform[2], _ll = new Transform[2], _foot = new Transform[2], _ua = new Transform[2], _la = new Transform[2], _hand = new Transform[2];
        Transform[] _posed; Quaternion[] _restLocal; Vector3 _hipsRestLocalPos;
        readonly Quaternion[] _footRootRel = new Quaternion[2];
        Vector3 _headFwdLocal; float _ankleH, _hipAnkleMax;
        readonly Transform[][] _fing = new Transform[2][];   // index..little × proximal, intermediate, distal
        readonly Vector3[] _fingerLocal = new Vector3[2], _palmLocal = new Vector3[2];
        SkinnedMeshRenderer _smr; LineRenderer _rope; Material _ropeMat;
        bool _drawing, _firstPerson;

        // boat binding
        SailorBoatProfile _prof; string _boundId; float _nextBindTry;
        Transform _ext, _extJoint, _sheetNode;
        Vector3 _extRestLocalPos; Quaternion _extRestLocalRot; Vector3 _extTipLocal, _extPivotInParent; bool _extPivotIsOrigin; float _extLen;
        ClassBoatView _classView; CatamaranCrewController _crew;

        // state
        Vector3 _w = new Vector3(1, 0, 0);      // stance weights (seated, hiking, trapeze)
        Vector3 _hipLocal, _feetLocal; bool _haveState;
        Vector3 _fwdLocal = Vector3.forward, _upLocal = Vector3.up;
        float _crossFromZ, _crossToZ; bool _crossing; int _lastSide;
        float _prevSheet, _pull; Vector3 _prevBoatPos, _prevBoatVel, _heaveAcc; Vector3 _prevBow; float _yawRate;
        Vector3 _gripW; bool _haveGrip;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttach();
        }
        static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryAttach();
        static void TryAttach()
        {
            if (FindFirstObjectByType<SailorRigController>() != null) return;
            var sr = FindFirstObjectByType<SimRunner>();
            if (sr == null || Resources.Load<GameObject>(ResourcePath) == null) return;
            var go = new GameObject("SailorRigController");
            go.AddComponent<SailorRigController>().runner = sr;
        }

        public void SetFirstPerson(bool on)
        {
            _firstPerson = on;
            if (_smr != null) _smr.shadowCastingMode = on ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        void Awake() { ActiveInstance = this; if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }
        void OnEnable() { ActiveInstance = this; if (runner != null) runner.Rebuilt += OnRebuilt; }
        void OnDisable()
        {
            if (runner != null) runner.Rebuilt -= OnRebuilt;
            Hide(); RestoreExtension();
            if (ActiveInstance == this) ActiveInstance = null;
        }
        void OnDestroy() { if (_rig != null) Destroy(_rig.gameObject); if (_ropeMat != null) Destroy(_ropeMat); }
        void OnRebuilt() { RestoreExtension(); _boundId = null; _haveState = false; _haveGrip = false; }

        // ---------- rig setup ----------
        bool EnsureRig()
        {
            if (_rig != null) return true;
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null) return false;
            var go = Instantiate(prefab); go.name = "Sailor"; _rig = go.transform; _root = _rig;
            var anim = go.GetComponentInChildren<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) { Debug.LogWarning("[FoilLab] SailorRig: no Humanoid avatar"); Destroy(go); _rig = null; return false; }
            _hips = anim.GetBoneTransform(HumanBodyBones.Hips); _spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            _chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            _neck = anim.GetBoneTransform(HumanBodyBones.Neck); _head = anim.GetBoneTransform(HumanBodyBones.Head);
            _ul[0] = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg); _ll[0] = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); _foot[0] = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            _ul[1] = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg); _ll[1] = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg); _foot[1] = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            _ua[0] = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); _la[0] = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); _hand[0] = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            _ua[1] = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); _la[1] = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); _hand[1] = anim.GetBoneTransform(HumanBodyBones.RightHand);
            var toes = anim.GetBoneTransform(HumanBodyBones.LeftToes);
            anim.enabled = false;   // posed by hand; an Animator without a controller would otherwise hold the bind pose

            for (int i = 0; i < 2; i++)
            {
                _fing[i] = new Transform[12];
                for (int k = 0; k < 12; k++) _fing[i][k] = anim.GetBoneTransform((HumanBodyBones)((i == 0 ? 24 : 39) + 3 + k));   // skip the thumb
            }
            var posed = new System.Collections.Generic.List<Transform> { _hips, _spine, _chest, _neck, _head, _ul[0], _ll[0], _foot[0], _ul[1], _ll[1], _foot[1], _ua[0], _la[0], _hand[0], _ua[1], _la[1], _hand[1] };
            for (int i = 0; i < 2; i++) posed.AddRange(_fing[i]);
            _posed = posed.ToArray();
            _restLocal = new Quaternion[_posed.Length];
            for (int i = 0; i < _posed.Length; i++) _restLocal[i] = _posed[i] != null ? _posed[i].localRotation : Quaternion.identity;
            _hipsRestLocalPos = _hips.localPosition;
            _root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 2; i++) _footRootRel[i] = _foot[i].rotation;
            _headFwdLocal = Quaternion.Inverse(_head.rotation) * Vector3.forward;
            _hipAnkleMax = Vector3.Distance(_hips.position, (_foot[0].position + _foot[1].position) * 0.5f);
            for (int i = 0; i < 2; i++)   // A-pose: fingers along the hand, palm facing down and in toward the thigh
            {
                var mid = anim.GetBoneTransform(i == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                Vector3 fd = (mid != null ? mid.position - _hand[i].position : _hand[i].position - _la[i].position).normalized;
                Vector3 inward = new Vector3(_hips.position.x - _hand[i].position.x, 0f, 0f).normalized;
                Vector3 pn = Vector3.ProjectOnPlane(Vector3.down * 0.7f + inward * 0.7f, fd).normalized;
                _fingerLocal[i] = _hand[i].InverseTransformDirection(fd); _palmLocal[i] = _hand[i].InverseTransformDirection(pn);
            }
            float sole = toes != null ? toes.position.y - 0.03f : 0f;
            _ankleH = Mathf.Max(0.04f, _foot[0].position.y - sole);

            _smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (_smr != null)
            {
                _smr.updateWhenOffscreen = false; _smr.skinnedMotionVectors = false;
                _smr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                _smr.shadowCastingMode = _firstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                _smr.localBounds = new Bounds(new Vector3(0, 0.9f, 0), new Vector3(3f, 3f, 3f));   // generous: the pose leaves the bind volume
            }
            var ropeGo = new GameObject("MainsheetTail"); ropeGo.transform.SetParent(_rig, false);
            _rope = ropeGo.AddComponent<LineRenderer>();
            var sh = Shader.Find("FoilLab/BoatLit") ?? Shader.Find("HDRP/Lit");
            _ropeMat = new Material(sh) { name = "SailorRope" };
            _ropeMat.SetColor("_BaseColor", new Color(0.82f, 0.80f, 0.74f)); _ropeMat.SetColor("_Color", new Color(0.82f, 0.80f, 0.74f));
            _rope.sharedMaterial = _ropeMat; _rope.positionCount = 2; _rope.useWorldSpace = true;
            _rope.startWidth = _rope.endWidth = 0.009f; _rope.numCapVertices = 0; _rope.shadowCastingMode = ShadowCastingMode.Off;
            _rig.gameObject.SetActive(false);
            return true;
        }

        void Hide()
        {
            _drawing = false;
            if (_rig != null && _rig.gameObject.activeSelf) _rig.gameObject.SetActive(false);
        }

        // ---------- boat binding (allocates only while a boat's glb nodes are still unresolved) ----------
        void Bind(string id)
        {
            if (_boundId == id && (_prof == null || _ext != null || Time.unscaledTime < _nextBindTry)) return;
            if (_boundId != id) { RestoreExtension(); _ext = _extJoint = _sheetNode = null; _boundId = id; _prof = SailorBoatProfile.For(id); _nextBindTry = 0; }
            if (_prof == null || Time.unscaledTime < _nextBindTry) return;
            _nextBindTry = Time.unscaledTime + 1f;
            if (_classView == null) _classView = FindFirstObjectByType<ClassBoatView>();
            if (_crew == null) _crew = CatamaranCrewController.ActiveInstance;
            Transform holder = null;
            foreach (var d in FindObjectsByType<GlbHardwareDriver>(FindObjectsSortMode.None))
                if (d.isActiveAndEnabled && string.Equals(d.ClassId, id, System.StringComparison.OrdinalIgnoreCase)) { holder = d.transform; break; }
            if (holder == null) return;
            foreach (var t in holder.GetComponentsInChildren<Transform>(true))
            {
                if (_prof.ExtensionNode != null && t.name == _prof.ExtensionNode) _ext = t;
                else if (_prof.ExtensionJointNode != null && t.name == _prof.ExtensionJointNode) _extJoint = t;
                else if (_prof.SheetNode != null && t.name == _prof.SheetNode) _sheetNode = t;
            }
            if (_ext != null) BindExtension();
        }

        void BindExtension()
        {
            _extRestLocalPos = _ext.localPosition; _extRestLocalRot = _ext.localRotation;
            var mf = _ext.GetComponent<MeshFilter>();
            Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.forward * 0.5f, new Vector3(0.02f, 0.02f, 1f));
            Vector3 pivotLocal;   // in the extension's own space
            if (_extJoint != null)
            {
                var r = _extJoint.GetComponent<Renderer>();
                Vector3 jw = r != null ? r.bounds.center : _extJoint.position;
                pivotLocal = _ext.InverseTransformPoint(jw); _extPivotIsOrigin = false;
            }
            else { pivotLocal = Vector3.zero; _extPivotIsOrigin = true; }
            // the grip: the end of the mesh's long axis farther from the pivot
            Vector3 e = b.extents; int ax = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
            Vector3 axis = ax == 0 ? Vector3.right : ax == 1 ? Vector3.up : Vector3.forward;
            Vector3 p0 = b.center + axis * e[ax], p1 = b.center - axis * e[ax];
            _extTipLocal = (p0 - pivotLocal).sqrMagnitude > (p1 - pivotLocal).sqrMagnitude ? p0 : p1;
            _extPivotInParent = _ext.parent != null ? _ext.parent.InverseTransformPoint(_ext.TransformPoint(pivotLocal)) : _ext.TransformPoint(pivotLocal);
            _extLen = Vector3.Scale(_extTipLocal - pivotLocal, _ext.lossyScale).magnitude;
        }

        void RestoreExtension()
        {
            if (_ext != null) { _ext.localPosition = _extRestLocalPos; _ext.localRotation = _extRestLocalRot; }
        }

        // ---------- per frame ----------
        void LateUpdate()
        {
            if (runner == null || runner.Sim == null) { Hide(); return; }
            var sim = runner.Sim; var boat = sim.Boat;
            Bind(boat.Id);
            if (_prof == null || !EnsureRig()) { Hide(); return; }
            if (_prof.SmallCat && (_crew == null || !_crew.isActiveAndEnabled)) { _crew = CatamaranCrewController.ActiveInstance; if (_crew == null) { Hide(); return; } }

            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.1f);
            runner.GetInterpolatedPose(out var boatPos, out var boatRot);
            if (!_rig.gameObject.activeSelf) _rig.gameObject.SetActive(true);
            _drawing = true;
            if (_classView != null) _classView.SetLocalCrewReplacement(true);

            var o = sim.Out;
            // --- sim → stance, side, targets (web frame, boat-local) ---
            SailorStance stance; int side; Vector3 hipT, feetT; float rail = 1f;
            if (_prof.SmallCat)
            {
                var m = _crew.Model;
                side = m.ActiveSide >= 0 ? 1 : -1;
                stance = m.IsCrossing ? SailorStance.Seated : m.Stance == CatamaranCrewStance.Trapeze ? SailorStance.Trapeze
                       : m.Stance == CatamaranCrewStance.Hiking ? SailorStance.Hiking : SailorStance.Seated;
                var sc = SmallCatBuoyancy.ProfileFor(boat.Id); rail = sc != null ? (float)sc.RailZ : (float)boat.Hull.CentreZ;
                float tram = (float)boat.Hull.TramY;
                Vector3 pos = V(m.Pos), hook = V(m.HarnessHookLocal);
                Vector3 seat = new Vector3(pos.x, tram + _prof.SeatAboveTramp, pos.z);
                Vector3 hike = new Vector3(pos.x, tram + _prof.HikeAboveTramp, side * (rail + _prof.HikeOutboardOfRail));
                hipT = stance == SailorStance.Trapeze ? hook : stance == SailorStance.Hiking ? hike : seat;
                feetT = V(m.FeetLocal);
                if (!float.IsNaN(_prof.TrampY))
                {   // stand on what the glb really has: the fabric inside the tramp edge, the hull deck outboard of it
                    float half = sc != null ? (float)sc.TrampHalfZ : 0.97f;
                    float onHull = Mathf.SmoothStep(0f, 1f, (Mathf.Abs(feetT.z) - half) / 0.06f);
                    feetT.y = Mathf.Lerp(_prof.TrampY, _prof.HullTopY, onHull);
                    seat.y = hike.y = _prof.TrampY + _prof.SeatAboveTramp;
                    hike.y = _prof.TrampY + _prof.HikeAboveTramp;
                    hipT = stance == SailorStance.Trapeze ? hook : stance == SailorStance.Hiking ? hike : seat;
                }
            }
            else
            {
                side = o.CrewSide < 0 ? -1 : 1;
                stance = o.CrewMode == CrewMode.Hike || o.CrewMode == CrewMode.Trapeze ? SailorStance.Hiking : SailorStance.Seated;
                float x = Mathf.Clamp((float)o.CrewX, _prof.HipXRange.x, _prof.HipXRange.y);
                hipT = new Vector3(x, _prof.SeatHipY, side * (stance == SailorStance.Hiking ? _prof.HikeHipZ : _prof.SeatHipZ));
                feetT = new Vector3(x + _prof.FeetAhead, _prof.FeetY, side * _prof.FeetZ);
            }
            float crouch = Mathf.Clamp01((float)o.CrewCrouch);

            if (!_haveState) { _hipLocal = hipT; _feetLocal = feetT; _w = SailorIk.StanceTarget(stance); _lastSide = side; _prevBoatPos = boatPos; _prevBoatVel = Vector3.zero; _prevBow = boatRot * Vector3.right; _prevSheet = (float)sim.Ctl.MainSheet; _haveState = true; }
            _w = SailorIk.BlendStance(_w, stance, stanceK, dt);

            // side swap: remember where the crossing started so the duck peaks mid-way, not at either rail
            if (side != _lastSide) { _crossFromZ = _hipLocal.z; _crossToZ = hipT.z; _crossing = true; _lastSide = side; }
            if (_crossing) { _crossToZ = hipT.z; if (Mathf.Abs(_hipLocal.z - _crossToZ) < 0.05f) _crossing = false; }
            float duck = _crossing ? SailorIk.Duck(_crossFromZ, _crossToZ, _hipLocal.z) : 0f;
            _hipLocal = SailorIk.Damp(_hipLocal, hipT, hipK, dt);
            _feetLocal = SailorIk.Damp(_feetLocal, feetT, hipK, dt);

            // --- boat motion: heave acceleration (knee flex), yaw rate (look into the turn) ---
            if (dt > 1e-4f)
            {
                Vector3 vel = (boatPos - _prevBoatPos) / dt;
                _heaveAcc = SailorIk.Damp(_heaveAcc, (vel - _prevBoatVel) / dt, 6f, dt);
                _prevBoatVel = vel; _prevBoatPos = boatPos;
                Vector3 bow = boatRot * Vector3.right; bow.y = 0;
                if (bow.sqrMagnitude > 1e-6f && _prevBow.sqrMagnitude > 1e-6f) _yawRate = SailorIk.Damp(_yawRate, Vector3.SignedAngle(_prevBow, bow, Vector3.up) / dt, 4f, dt);
                _prevBow = bow;
                float sheet = (float)sim.Ctl.MainSheet;
                _pull = SailorIk.Damp(_pull, Mathf.Clamp(-(sheet - _prevSheet) / dt / 25f, -1f, 1f), 5f, dt);   // + while sheeting in
                _prevSheet = sheet;
            }

            // --- body frame in boat-local Unity space ---
            float s = side;
            Vector3 bowL = Vector3.right, upL = Vector3.up, outL = new Vector3(0, 0, -s);   // web +z (starboard) is Unity -z
            Vector3 hipU = U(_hipLocal), feetU = U(_feetLocal);
            Vector3 fSeat = (bowL * 0.8f - outL * 0.6f).normalized, uSeat = (upL * 0.96f + outL * 0.22f - bowL * 0.06f).normalized;
            Vector3 fHike = (bowL * 0.75f - outL * 0.5f + upL * 0.3f).normalized, uHike = (upL * 0.6f + outL * 0.8f).normalized;
            Vector3 uTrap = (hipU - feetU); uTrap = uTrap.sqrMagnitude > 1e-4f ? (uTrap.normalized + outL * 0.25f).normalized : outL;
            Vector3 fTrap = Vector3.ProjectOnPlane(upL * 0.75f + bowL * 0.65f, uTrap).normalized;
            float lean = _w.y * _prof.HikeLean, sit = _w.x + _w.y - lean;   // a partial hike keeps the rest of its weight on the seated frame
            Vector3 up = (uSeat * sit + uHike * lean + uTrap * _w.z).normalized;
            Vector3 fwd = (fSeat * sit + fHike * lean + fTrap * _w.z);
            float fold = duck * 0.55f + crouch * 0.35f;                     // radians-ish: fold the torso forward under the boom
            up = (up + fwd.normalized * fold).normalized;
            _upLocal = SailorIk.Damp(_upLocal, up, frameK, dt).normalized;
            _fwdLocal = SailorIk.Damp(_fwdLocal, Vector3.ProjectOnPlane(fwd, _upLocal), frameK, dt);
            Vector3 fwdOrtho = Vector3.ProjectOnPlane(_fwdLocal, _upLocal);
            if (fwdOrtho.sqrMagnitude < 1e-6f) fwdOrtho = bowL;

            // hips: duck / crouch lower them; on the wire the knees flex with heave
            Vector3 hipAdj = hipU - upL * (0.14f * duck + 0.10f * crouch);
            float flex = Mathf.Clamp(Vector3.Dot(Quaternion.Inverse(boatRot) * _heaveAcc, upL) * 0.006f, -0.05f, 0.05f) * _w.z;
            hipAdj += (feetU - hipU).normalized * flex;
            float t = Time.time;
            hipAdj += Vector3.Cross(upL, fwdOrtho).normalized * (0.006f * Mathf.Sin(t * 0.9f));   // balance micro-sway

            {   // legs only reach so far: bring the hips to the planted feet rather than lifting the feet off the deck
                Vector3 ankleMid = feetU + upL * _ankleH, toH = hipAdj - ankleMid; float maxD = _hipAnkleMax * 0.985f;
                if (toH.magnitude > maxD) hipAdj = ankleMid + toH.normalized * maxD;
            }

            // --- pose: reset to bind, then root, spine, legs, arms, head ---
            for (int i = 0; i < _posed.Length; i++) if (_posed[i] != null) _posed[i].localRotation = _restLocal[i];
            _hips.localPosition = _hipsRestLocalPos;
            Quaternion bodyL = Quaternion.LookRotation(fwdOrtho.normalized, _upLocal);
            _root.rotation = boatRot * bodyL;
            _root.position = boatPos;
            Vector3 hipW = boatPos + boatRot * hipAdj;
            _root.position += hipW - _hips.position;

            Vector3 upW = boatRot * upL, bowW = boatRot * bowL, outW = boatRot * outL;
            Vector3 bodyRight = _root.right;
            if (_chest != null)
            {
                float breath = breathDeg * Mathf.Sin(t * 1.7f);
                _chest.rotation = Quaternion.AngleAxis(breath - 6f * _w.y, bodyRight) * _chest.rotation;   // hiking: shoulders back for leverage
            }

            // legs
            Vector3 feetW = boatPos + boatRot * feetU;
            Vector3 surfUp = (upW * (1f - 0.35f * _w.z) + outW * 0.35f * _w.z).normalized;
            Vector3 toeDir = Vector3.ProjectOnPlane(_root.forward * (1f - _w.z) + bowW * _w.z, surfUp);
            if (toeDir.sqrMagnitude < 1e-6f) toeDir = Vector3.ProjectOnPlane(bowW, surfUp);
            toeDir.Normalize();
            Vector3 lateral = Vector3.Cross(surfUp, toeDir).normalized;   // the body's right on the surface
            for (int i = 0; i < 2; i++)
            {
                float lr = i == 0 ? -1f : 1f;                              // left / right foot
                float stagger = (i == 0 ? 0.13f : -0.06f) * _w.z;            // on the wire one foot leads
                Vector3 sole = feetW + lateral * (0.11f * lr) + bowW * stagger;
                Vector3 ankle = sole + surfUp * _ankleH;
                Vector3 knee = (_ul[i].position + ankle) * 0.5f + (_root.forward * 0.6f + upW * 0.5f * (1f - _w.z)).normalized * 0.5f;
                SailorIk.SolveChain(_ul[i], _ll[i], _foot[i], ankle, knee);
                _foot[i].rotation = Quaternion.LookRotation(toeDir, surfUp) * _footRootRel[i];
            }

            // arms: the hand nearer the tiller steers, the other trims, so neither arm crosses the body
            bool haveExt = _ext != null && _extLen > 0.05f;
            Vector3 pivotW = haveExt ? (_ext.parent != null ? _ext.parent.TransformPoint(_extPivotInParent) : _extPivotInParent) : boatPos;
            int helm = Vector3.Dot(pivotW - _hips.position, bodyRight) >= 0f ? 1 : 0, trim = 1 - helm;
            Vector3 helmShoulder = _ua[helm].position;
            Vector3 helmPole = helmShoulder - upW * 0.5f - _root.forward * 0.15f + (helm == 0 ? -bodyRight : bodyRight) * 0.35f;
            Vector3 natural = helmShoulder - upW * 0.42f + _root.forward * 0.18f - bowW * 0.12f;
            Vector3 gripTarget = natural;
            if (haveExt)
            {
                RestoreExtension();
                Vector3 g = SailorIk.StickGrip(pivotW, natural, _extLen);
                _gripW = _haveGrip ? SailorIk.Damp(_gripW, g, gripK, dt) : g; _haveGrip = true;
                Vector3 tipW = _ext.TransformPoint(_extTipLocal);
                Quaternion aim = Quaternion.FromToRotation(tipW - pivotW, _gripW - pivotW);
                _ext.rotation = aim * _ext.rotation;
                if (!_extPivotIsOrigin) _ext.position = pivotW + aim * (_ext.position - pivotW);
                tipW = _ext.TransformPoint(_extTipLocal);
                Vector3 stick = (tipW - pivotW).normalized;
                Vector3 grip = tipW - stick * 0.09f;   // the fist sits just short of the end of the extension
                SailorIk.SolveChain(_ua[helm], _la[helm], _hand[helm], grip, helmPole);
                WrapHand(helm, grip, stick, helmPole);
            }
            else SailorIk.SolveChain(_ua[helm], _la[helm], _hand[helm], gripTarget, helmPole);

            Vector3 anchorW = _sheetNode != null ? _sheetNode.position : boatPos + boatRot * U(_prof.SheetAnchor);
            Vector3 chestW = _chest != null ? _chest.position : _hips.position + upW * 0.4f;
            Vector3 toA = anchorW - chestW; float dA = toA.magnitude;
            float reach = Mathf.Clamp(0.46f - 0.14f * _pull, 0.25f, 0.6f);
            Vector3 sheetHand = dA > reach ? chestW + _root.forward * 0.12f + toA * (reach / dA) : anchorW;
            float sgn = trim == 0 ? -1f : 1f, lat = Vector3.Dot(sheetHand - chestW, bodyRight);
            if (lat * sgn < 0.10f) sheetHand += bodyRight * (sgn * 0.10f - lat);   // keep the trim hand on its own side of the chest
            SailorIk.SolveChain(_ua[trim], _la[trim], _hand[trim], sheetHand, _ua[trim].position - upW * 0.5f + (trim == 0 ? -bodyRight : bodyRight) * 0.3f);
            if (_rope != null) { _rope.SetPosition(0, anchorW); _rope.SetPosition(1, _hand[trim].position); }

            // head: the luff, swung into the turn
            if (_head != null && headLookWeight > 0f)
            {
                Vector3 look = boatPos + boatRot * U(new Vector3(_prof.LookAt.x, _prof.LookAt.y, 0f));
                look += Vector3.Cross(Vector3.up, bowW).normalized * Mathf.Clamp(_yawRate * 0.04f, -1.5f, 1.5f);
                Vector3 want = look - _head.position;
                Vector3 bodyF = _root.forward;
                float ang = Vector3.Angle(bodyF, want);
                if (ang > maxHeadYaw) want = Vector3.Slerp(bodyF, want.normalized, maxHeadYaw / ang);
                Vector3 cur = _head.rotation * _headFwdLocal;
                Quaternion q = Quaternion.FromToRotation(cur, want);
                if (_neck != null) { _neck.rotation = Quaternion.Slerp(Quaternion.identity, q, 0.4f * headLookWeight) * _neck.rotation; cur = _head.rotation * _headFwdLocal; q = Quaternion.FromToRotation(cur, want); }
                _head.rotation = Quaternion.Slerp(Quaternion.identity, q, headLookWeight) * _head.rotation;
            }
        }

        // Closes hand i around a stick at grip (axis stick): fingers across it, palm toward it, wrist set back so the stick runs through the palm.
        void WrapHand(int i, Vector3 grip, Vector3 stick, Vector3 pole)
        {
            Transform h = _hand[i];
            Vector3 F = Vector3.ProjectOnPlane(h.TransformDirection(_fingerLocal[i]), stick);
            if (F.sqrMagnitude < 1e-4f) F = Vector3.ProjectOnPlane(_root.forward, stick);
            F.Normalize();
            Vector3 P = Vector3.Cross(stick, F);
            if (Vector3.Dot(P, h.TransformDirection(_palmLocal[i])) < 0f) P = -P;
            SailorIk.SolveChain(_ua[i], _la[i], h, grip - P * 0.02f - F * 0.05f, pole);
            Quaternion r0 = Quaternion.LookRotation(h.TransformDirection(_fingerLocal[i]), h.TransformDirection(_palmLocal[i]));
            h.rotation = Quaternion.LookRotation(F, P) * Quaternion.Inverse(r0) * h.rotation;
            Vector3 axis = Vector3.Cross(F, P).normalized;   // curls the fingertips toward the palm
            for (int k = 0; k < 12; k++)
            {
                var f = _fing[i][k]; if (f == null) continue;
                int j = k % 3;
                f.rotation = Quaternion.AngleAxis((j == 0 ? 55f : j == 1 ? 70f : 40f) * (k >= 9 ? 1.15f : 1f), axis) * f.rotation;
            }
        }

        static Vector3 V(V3 p) => new Vector3((float)p.x, (float)p.y, (float)p.z);   // web frame, kept as web
        static Vector3 U(Vector3 web) => new Vector3(web.x, web.y, -web.z);          // web → boat-local Unity
    }
}
