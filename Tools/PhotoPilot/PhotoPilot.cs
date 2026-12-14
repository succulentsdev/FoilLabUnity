using UnityEngine;
using System.Collections.Generic;
using System.IO;
namespace FoilLab.EditorTools
{
    // Editor only. Install in a disposable capture checkout.
    public static class PhotoPilot
    {
        public static void Compare(System.Action draw)
        {
            var lake = FoilLab.FoilLabLaunch.Lake;
            bool sd = lake == "sandiego";
            if (!sd && lake != "cda") throw new System.Exception("Select San Diego or CDA");
            string path = "Tools/PhotoPilot/" + (sd ? "hyatt" : "east");
            var col = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
            var mask = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
            var mats = new Dictionary<MeshRenderer, Material>();
            var copies = new Dictionary<Material, Material>();

            try
            {
                if (!ImageConversion.LoadImage(col, File.ReadAllBytes(path + "Color.png")) || !ImageConversion.LoadImage(mask, File.ReadAllBytes(path + "Mask.png"))) throw new System.Exception("Texture missing");
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    var m = r.sharedMaterial;
                    if (!m || (sd ? m.name != "hero facade OfficeBuildingFacadeForCityGood" : m.name != "cda facade resort")) continue;
                    mats.Add(r, m);
                    if (copies.ContainsKey(m)) continue;
                    var p = new Material(m); copies.Add(m, p);
                    p.SetTexture("_FacadeAlbedo", col); p.SetTexture("_FacadeMask", mask);
                    p.SetTexture("_FacadeNormal", Texture2D.normalTexture);
                    p.SetFloat("_FacadeSize", sd ? 19.6f : 4.9f);
                    p.SetColor("_FacadeStoneTint", new Color(.6f, .54f, .44f, .18f));
                    p.SetColor("_FacadeGlassTint", new Color(.036f, .067f, .104f, .52f));
                }
                if (mats.Count == 0) throw new System.Exception("No matching landmark");

                foreach (var pair in mats) pair.Key.sharedMaterial = copies[pair.Value];
                Debug.Log("PhotoPilot " + lake + " matched " + mats.Count + " renderers");
                draw();
            }
            finally
            {
                foreach (var pair in mats) pair.Key.sharedMaterial = pair.Value;
                foreach (var m in copies.Values) Object.DestroyImmediate(m);
                Object.DestroyImmediate(col);
                Object.DestroyImmediate(mask);
            }
        }
    }
}
