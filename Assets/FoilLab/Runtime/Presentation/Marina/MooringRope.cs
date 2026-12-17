// MooringRope.cs — a mooring line drawn from the boat's tie point to the cleat: a LineRenderer along a parabolic catenary whose sag
// comes from the sim line's slack (taut: nearly straight, slack: hangs toward the water). Positions go into a fixed array: no
// per-frame allocation.
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class MooringRope
    {
        const int N = 14;
        readonly LineRenderer _lr;
        readonly Vector3[] _pts = new Vector3[N];
        float _sag;

        public MooringRope(Transform parent, Material mat, string name)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            _lr = go.AddComponent<LineRenderer>();
            _lr.sharedMaterial = mat; _lr.positionCount = N; _lr.useWorldSpace = true;
            _lr.widthMultiplier = 0.022f; _lr.numCapVertices = 2; _lr.numCornerVertices = 1;
            _lr.shadowCastingMode = ShadowCastingMode.On; _lr.receiveShadows = true; _lr.textureMode = LineTextureMode.Tile;
            _lr.enabled = false;
        }

        public bool Visible { get => _lr.enabled; set { if (_lr.enabled != value) _lr.enabled = value; } }

        /// <summary>Redraw between a (boat) and b (cleat). slack: the sim line's rest length minus the straight distance (m, + = slack).</summary>
        public void Draw(Vector3 a, Vector3 b, float slack, float dt)
        {
            float len = Vector3.Distance(a, b);
            // a slack line of extra length e over span d hangs about sqrt(3·d·e / 8) at mid-span; a taut one keeps a little sag
            float target = slack > 0 ? Mathf.Sqrt(0.375f * len * slack) : 0.012f * len;
            target = Mathf.Min(target, Mathf.Max(0.1f, Mathf.Min(a.y, b.y) + 0.15f));   // hangs to the water at most
            _sag = Mathf.Lerp(_sag, target, 1 - Mathf.Exp(-dt / 0.15f));
            for (int i = 0; i < N; i++)
            {
                float t = i / (float)(N - 1);
                var p = Vector3.LerpUnclamped(a, b, t);
                p.y -= 4f * _sag * t * (1 - t);
                _pts[i] = p;
            }
            _lr.SetPositions(_pts);
            Visible = true;
        }

        public void Destroy() { if (_lr != null) Object.Destroy(_lr.gameObject); }
    }
}
