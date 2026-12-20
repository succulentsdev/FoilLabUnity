// GlbAssetOwner.cs — sits on a loaded glb's holder and frees what that glb brought when the holder is destroyed: glTFast's
// import (its meshes, textures and materials) and the BoatLit materials GlbBoatView swapped in. A copy made with Instantiate
// gets an empty owner (the fields are not serialized), so it never frees the original's assets.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public sealed class GlbAssetOwner : MonoBehaviour
    {
        [NonSerialized] public IDisposable Import;
        [NonSerialized] public readonly List<Material> Materials = new List<Material>();

        public static GlbAssetOwner On(GameObject go) { var o = go.GetComponent<GlbAssetOwner>(); return o != null ? o : go.AddComponent<GlbAssetOwner>(); }

        void OnDestroy()
        {
            foreach (var m in Materials) if (m != null) Destroy(m);
            Materials.Clear();
            Import?.Dispose(); Import = null;
        }
    }
}
