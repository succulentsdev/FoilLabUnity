// DrumTapeGraphic.cs - the horizontal wind compass's drum: the baked tape skin (Resources/HUD/Compass/tape/band.png, 360 deg wide,
// wrapping) drawn on a vertical cylinder seen head-on through the housing's window. The mesh is a row of thin strips across the drum:
// a strip at drum angle phi sits at x = sin(phi) and shows the tape at (phi / K) off the centre, so marks bunch up and darken toward
// the window's edges like a real drum card. K is set so the centre of the drum is not stretched (the skin's own aspect).
// Centre is the tape coordinate under the lubber (degrees off the apparent wind; the skin's 0 is the wind arrow).
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DrumTapeGraphic : MaskableGraphic
    {
        const int Strips = 72;
        /// <summary>Drum angle at the window's edges, degrees (just short of 90, so the edge marks still read).</summary>
        public const float EdgePhiDeg = 80f;

        Texture _tex;
        float _centreDeg;

        public override Texture mainTexture => _tex != null ? _tex : s_WhiteTexture;

        public Texture Skin
        {
            get => _tex;
            set { if (_tex == value) return; _tex = value; SetMaterialDirty(); SetVerticesDirty(); }
        }

        /// <summary>Tape coordinate (degrees) under the window's centre.</summary>
        public float CentreDeg
        {
            get => _centreDeg;
            set { if (Mathf.Approximately(_centreDeg, value)) return; _centreDeg = value; SetVerticesDirty(); }
        }

        /// <summary>Tape degrees per drum degree. Unstretched at the centre: the window's px per tape degree equals the skin's, scaled to the window height.</summary>
        public float K
        {
            get
            {
                var r = rectTransform.rect;
                float aspect = _tex != null && _tex.height > 0 ? (float)_tex.width / _tex.height : 12f;   // skin: 360 deg wide
                float pxPerTapeDeg = r.height * aspect / 360f;                                              // at the window's scale
                float pxPerDrumDeg = r.width * 0.5f / Mathf.Sin(EdgePhiDeg * Mathf.Deg2Rad) * Mathf.Deg2Rad; // x = R sin(phi), at phi = 0
                return pxPerTapeDeg > 0 ? pxPerDrumDeg / pxPerTapeDeg : 1f;
            }
        }

        /// <summary>Window x (local, from the centre) of a point at boat-relative angle off the lubber, degrees of tape; NaN when it is round the back.</summary>
        public float XOf(float tapeDegFromCentre)
        {
            float phi = tapeDegFromCentre * K;
            if (Mathf.Abs(phi) > EdgePhiDeg) return float.NaN;
            var r = rectTransform.rect;
            return r.width * 0.5f * Mathf.Sin(phi * Mathf.Deg2Rad) / Mathf.Sin(EdgePhiDeg * Mathf.Deg2Rad);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            float k = K, sEdge = Mathf.Sin(EdgePhiDeg * Mathf.Deg2Rad);
            var c32 = (Color32)color;
            for (int i = 0; i <= Strips; i++)
            {
                float phi = Mathf.Lerp(-EdgePhiDeg, EdgePhiDeg, i / (float)Strips);
                float pr = phi * Mathf.Deg2Rad;
                float x = r.center.x + r.width * 0.5f * Mathf.Sin(pr) / sEdge;
                float u = 0.5f + (_centreDeg + phi / k) / 360f;
                // lit from the front: the drum falls off toward its sides
                float lit = Mathf.Lerp(0.18f, 1f, Mathf.Pow(Mathf.Max(0f, Mathf.Cos(pr)), 0.9f));
                var c = new Color32((byte)(c32.r * lit), (byte)(c32.g * lit), (byte)(c32.b * lit), c32.a);
                vh.AddVert(new Vector3(x, r.yMin), c, new Vector4(u, 0f));
                vh.AddVert(new Vector3(x, r.yMax), c, new Vector4(u, 1f));
                if (i > 0) { int b = i * 2; vh.AddTriangle(b - 2, b - 1, b + 1); vh.AddTriangle(b - 2, b + 1, b); }
            }
        }
    }
}
