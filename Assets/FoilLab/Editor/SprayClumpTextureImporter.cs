// SprayClumpTextureImporter.cs — the spray clump flipbooks carry lighting and coverage data, not colour: import them
// linear (no sRGB), mipmapped, clamped, high-quality compressed, at full size.
using UnityEditor;
using UnityEngine;

namespace FoilLab
{
    sealed class SprayClumpTextureImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("FoilLabSprayClumps_")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 1;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
