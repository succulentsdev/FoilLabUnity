// SprayClumpTextureImporter.cs — the spray clump and hull foam-roll flipbooks carry lighting and coverage data, not colour: import them
// linear (no sRGB), mipmapped, clamped, at full size (4096). Light/coverage/normal atlases: trilinear, CompressedHQ.
// The _MV motion atlases carry optical flow (precision matters): bilinear, UNCOMPRESSED.
using UnityEditor;
using UnityEngine;

namespace FoilLab
{
    sealed class SprayClumpTextureImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("FoilLabSprayClumps_") && !assetPath.Contains("FoilLabHullRoll_")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            bool mv = assetPath.EndsWith("_MV.png");
            ti.filterMode = mv ? FilterMode.Bilinear : FilterMode.Trilinear;
            ti.anisoLevel = 1;
            ti.maxTextureSize = 4096;
            ti.textureCompression = mv ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            ti.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
