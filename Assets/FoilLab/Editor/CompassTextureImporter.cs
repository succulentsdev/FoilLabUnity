// CompassTextureImporter.cs - the HUD wind compass layers (Resources/HUD/Compass/<style>/*.png, baked by ArtSource/blend/hud-compass):
// UI colour art with soft alpha edges that the HUD rotates. sRGB, alpha is transparency (no dark fringes), trilinear mips so the 1024
// renders stay smooth at ~250 px, clamped, BC7 (CompressedHQ) so the zone gradient does not band.
using UnityEditor;
using UnityEngine;

namespace FoilLab
{
    sealed class CompassTextureImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/HUD/Compass/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 0;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
