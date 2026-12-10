using System;
using UnityEngine;

namespace FoilLab
{
    /// <summary>
    /// Packs per-instance matrices and float4 arrays into width-1024 RGBAFloat textures
    /// so instanced and point shaders can read them via LOAD_TEXTURE2D_LOD on WebGL 2.0
    /// (where StructuredBuffer is unsupported).
    /// </summary>
    public static class FoilLabDataTex
    {
        public const int Width = 1024;

        /// <summary>Allocates a point-filtered, non-mipmapped RGBAFloat data texture.</summary>
        public static Texture2D Create(int float4Count, string name = "FLDataTex")
        {
            int count = Mathf.Max(1, float4Count);
            int height = Mathf.Max(1, (count + Width - 1) / Width);
            return new Texture2D(Width, height, TextureFormat.RGBAFloat, false, true)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
            };
        }

        /// <summary>Creates and populates a data texture from a Vector4 array.</summary>
        public static Texture2D FromVector4s(Vector4[] src, int count = -1, string name = "FLDataTex", bool dynamic = false)
        {
            int n = count >= 0 ? Mathf.Min(count, src != null ? src.Length : 0) : (src != null ? src.Length : 0);
            var tex = Create(n, name);
            var padded = new Vector4[Width * tex.height];
            if (src != null && n > 0) Array.Copy(src, 0, padded, 0, n);
            tex.SetPixelData(padded, 0);
            tex.Apply(false, !dynamic);
            return tex;
        }

        /// <summary>Updates an existing dynamic Vector4 data texture without reallocating.</summary>
        public static void UpdateVector4s(Texture2D tex, Vector4[] src, int count, ref Vector4[] scratch)
        {
            if (tex == null) return;
            int total = Width * tex.height;
            if (scratch == null || scratch.Length != total) scratch = new Vector4[total];
            int n = Mathf.Clamp(count, 0, Mathf.Min(total, src != null ? src.Length : 0));
            if (src != null && n > 0) Array.Copy(src, 0, scratch, 0, n);
            tex.SetPixelData(scratch, 0);
            tex.Apply(false, false);
        }

        /// <summary>Creates and populates a data texture from a Matrix4x4 array (4 row float4s per matrix).</summary>
        public static Texture2D FromMatrices(Matrix4x4[] src, string name = "FLMatTex", bool dynamic = false)
        {
            int n = src != null ? src.Length : 0;
            var tex = Create(n * 4, name);
            var padded = new Vector4[Width * tex.height];
            if (src != null && n > 0) PackMatrices(src, n, padded);
            tex.SetPixelData(padded, 0);
            tex.Apply(false, !dynamic);
            return tex;
        }

        /// <summary>Updates an existing dynamic Matrix4x4 data texture without reallocating.</summary>
        public static void UpdateMatrices(Texture2D tex, Matrix4x4[] src, int count, ref Vector4[] scratch)
        {
            if (tex == null) return;
            int total = Width * tex.height;
            if (scratch == null || scratch.Length != total) scratch = new Vector4[total];
            int n = Mathf.Clamp(count, 0, Mathf.Min(total / 4, src != null ? src.Length : 0));
            if (src != null && n > 0) PackMatrices(src, n, scratch);
            tex.SetPixelData(scratch, 0);
            tex.Apply(false, false);
        }

        static void PackMatrices(Matrix4x4[] src, int count, Vector4[] dst)
        {
            for (int i = 0; i < count; i++)
            {
                Matrix4x4 m = src[i];
                int o = i * 4;
                dst[o] = new Vector4(m.m00, m.m01, m.m02, m.m03);
                dst[o + 1] = new Vector4(m.m10, m.m11, m.m12, m.m13);
                dst[o + 2] = new Vector4(m.m20, m.m21, m.m22, m.m23);
                dst[o + 3] = new Vector4(m.m30, m.m31, m.m32, m.m33);
            }
        }
    }
}
