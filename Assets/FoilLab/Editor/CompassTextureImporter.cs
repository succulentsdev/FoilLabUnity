// CompassTextureImporter.cs - the HUD wind compass layers (Resources/HUD/Compass/<style>/*.png, baked by ArtSource/blend/hud-compass):
// UI colour art with soft alpha edges that the HUD rotates. sRGB, alpha is transparency (no dark fringes), trilinear mips so the 1024
// renders stay smooth at ~250 px, clamped (the tape's drum skin repeats), BC7 (CompressedHQ) so the zone gradient does not band.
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
            // the horizontal tape's drum skin (tape/band.png) is 360 deg wide and wraps around the drum: it repeats in U and keeps its
            // full 4096 px width (11 px a degree); the tape housing is 2048 wide
            bool tape = assetPath.Replace('\\', '/').Contains("/Compass/tape/");
            bool band = tape && assetPath.EndsWith("band.png");
            ti.wrapModeU = band ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.wrapModeV = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = band ? 4 : 0;
            ti.maxTextureSize = band ? 4096 : tape ? 2048 : 1024;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
