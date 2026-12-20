// GlbTFastLoader.cs — the .glb boat loader (phase 7b) on glTFast. Compiled only when the glTFast package is installed (FoilLab.Glb.asmdef's
// define constraint); it registers itself with GlbBoatView at startup. Draco-compressed models (the add-boat pipeline's) also need the
// Draco for Unity package (com.unity.cloud.draco) that glTFast uses. Not compiled or run here: written against glTFast's documented
// GltfImport API (Load a URI, InstantiateMainSceneAsync under a parent).
using System;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;

namespace FoilLab
{
    static class GlbTFastLoader
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() { GlbBoatView.Loader = Load; }

        static async Task<bool> Load(string path, Transform parent)
        {
            var gltf = new GltfImport();
            string uri = path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? path
                : new Uri(path).AbsoluteUri;
            if (!await gltf.Load(uri) || parent == null || !await gltf.InstantiateMainSceneAsync(parent)) { gltf.Dispose(); return false; }
            GlbAssetOwner.On(parent.gameObject).Import = gltf;   // disposed when the holder is destroyed
            return true;
        }
    }
}
