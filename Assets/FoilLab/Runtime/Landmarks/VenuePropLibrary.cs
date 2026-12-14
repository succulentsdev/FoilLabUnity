// VenuePropLibrary.cs — the authored venue props (conifers, palms, snags, rocks, moored boats, harbour ships, dock / riprap surfaces)
// that Editor/VenuePropImporter.cs normalizes from ArtSource/VenueProps into Art/VenueProps. One small asset in Resources references
// the meshes and shared materials (like BoatPbrLibrary and CityFacadeLibrary); the placement code draws them instanced.
// Mesh conventions (Unity frame, metres):
//   trees, palms, snags: unit height (base at y 0, top at y 1), trunk base centred on x = z = 0; scale an instance by its height.
//   rocks, logs: real metres, bottom at y 0, centred; Embed is how deep the source author sank it below its ground.
//   houses: real metres, ground floor at y 0, footprint centred on x = z = 0, long axis along z (front toward +z where the model has one).
//   moored boats, ships: real metres, waterline at y 0, bow toward +z, starboard toward +x, hull centred on x = z = 0.
// Each LOD lists its own shared materials (one per submesh); MaxDistance is the camera distance (m) it is drawn up to.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    // new kinds are appended: the serialized library stores the integer
    public enum VenuePropKind { Conifer, Palm, Snag, Log, Rock, MooredBoat, Ship,
        Bush /* unit height */, Cactus /* unit height */, Grass /* metres, bottom y 0 */, Buoy /* metres, waterline y 0 */, Debris /* metres, bottom y 0: rope coils, wall kit, beach rock patches */, Wildlife /* metres, nose along +z */,
        House /* metres, bottom y 0, centred, front toward +z */ }

    public sealed class VenuePropLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Lod
        {
            public Mesh Mesh;
            public Material[] Materials;
            public float MaxDistance;
            public bool CastShadows = true;
            public int Triangles;
        }

        [Serializable]
        public sealed class Prop
        {
            public string Id;
            public VenuePropKind Kind;
            public string[] Venues;
            public Lod[] Lods;
            /// <summary>Real size of the source model (m): trees' height, boats' length overall / beam / draft below the waterline.</summary>
            public float Height, Length, Beam, Draft;
            /// <summary>Rocks and logs: how far below its authored ground the source sat (m, at scale 1).</summary>
            public float Embed;
            /// <summary>Submesh indices meant for per-instance tint (foliage, sail covers, hull paint).</summary>
            public int[] TintSubmeshes;
            public GameObject Prefab;
            public string Credit;
        }

        [Serializable]
        public sealed class Surface
        {
            public string Id;
            public Material Material;
            public float TileMetres;
            public string[] Venues;
            public string Credit;
        }

        public Prop[] Props = Array.Empty<Prop>();
        public Surface[] Surfaces = Array.Empty<Surface>();

        static VenuePropLibrary _cached;
        static bool _tried;

        /// <summary>The library in Resources/VenuePropLibrary, or null when it has not been imported.</summary>
        public static VenuePropLibrary Load()
        {
            if (_cached == null && !_tried) { _cached = Resources.Load<VenuePropLibrary>("VenuePropLibrary"); _tried = true; }
            return _cached;
        }

        public Prop Find(string id)
        {
            foreach (var p in Props) if (p != null && p.Id == id) return p;
            return null;
        }

        public IEnumerable<Prop> OfKind(VenuePropKind kind)
        {
            foreach (var p in Props) if (p != null && p.Kind == kind) yield return p;
        }

        public IEnumerable<Prop> ForVenue(string venue, VenuePropKind kind)
        {
            foreach (var p in OfKind(kind)) if (p.Venues != null && Array.IndexOf(p.Venues, venue) >= 0) yield return p;
        }

        public Surface FindSurface(string id)
        {
            foreach (var s in Surfaces) if (s != null && s.Id == id) return s;
            return null;
        }
    }
}
