// SailorBoatProfile.cs — per-boat crew anchors for the rigged sailor, in the boat's web frame (+x bow, +y up, +z starboard), written
// for the starboard side and mirrored in z for port. Small cats (Hobie 16) take seat / feet / harness from CatamaranCrewModel and only
// need heights here; the F-27 seats its helm on the cockpit coaming with feet on the sole (measured from the corsair-f27 glb).
using UnityEngine;

namespace FoilLab
{
    public sealed class SailorBoatProfile
    {
        public string ClassId;
        public bool SmallCat;              // feet, harness hook and lateral position come from CatamaranCrewModel
        public float SeatAboveTramp = 0.12f, HikeAboveTramp = 0.14f, HikeOutboardOfRail = 0.06f;   // small cats, m
        // Keelboat-style seat (not small cats): hip x range, hip height, hip z (seated / hiking); feet on the sole
        public Vector2 HipXRange; public float SeatHipY, SeatHipZ, HikeHipZ;
        public float FeetY, FeetZ, FeetAhead;
        public float TrampY = float.NaN, HullTopY = float.NaN;   // small cats: where the glb's trampoline fabric / hull deck really sit (boat-local m); feet stand on these, not the sim's TramY
        public float HikeLean = 1f;        // share of the full hiking lean (1 = cat-style flat out on the straps; a coaming seat leans less)
        // Tiller extension: the glb node to swing (its mesh's far end is the grip) and, when the node's origin is not the joint,
        // a node whose bounds centre is the joint. Sheet: the block the mainsheet tail leads from (glb node), else a fixed anchor.
        public string ExtensionNode, ExtensionJointNode;
        public string SheetNode; public Vector3 SheetAnchor;
        public Vector3 LookAt;             // what the helm watches: the luff / bow, web frame (z ignored)

        static readonly SailorBoatProfile Hobie16 = new SailorBoatProfile
        {
            ClassId = "hobie16", SmallCat = true,
            ExtensionNode = "Tiller",                         // hobie-16 glb: "Tiller" is the extension, pivoting at the crossbar centre
            TrampY = 0.771f, HullTopY = 0.605f,               // glb Trampoline top y 0.526 and Hull top y 0.360, + waterlineY 0.245
            SheetAnchor = new Vector3(-1.80f, 0.95f, 0f),     // traveller ratchet block on the rear beam (the glb carries no sheet)
            LookAt = new Vector3(2.6f, 1.6f, 0f),
        };

        static readonly SailorBoatProfile CorsairF27 = new SailorBoatProfile
        {
            ClassId = "corsairF27", SmallCat = false,
            HipXRange = new Vector2(-2.30f, -1.30f), SeatHipY = 1.50f, SeatHipZ = 0.80f, HikeHipZ = 0.98f,   // coaming caps: y 1.26-1.40, z ±0.81
            FeetY = 0.87f, FeetZ = 0.30f, FeetAhead = 0.32f,                                                  // cockpit sole y 0.83
            HikeLean = 0.4f,                                                                                 // sitting out on the coaming, not flat out
            ExtensionNode = "Tiller_Extension", ExtensionJointNode = "Tiller_Joint",
            SheetNode = "Traveler_Block_Sheave", SheetAnchor = new Vector3(-1.55f, 1.28f, 0f),
            LookAt = new Vector3(4.5f, 2.2f, 0f),
        };

        /// <summary>The profile for a boat class, or null (the boat keeps its existing crew drawing).</summary>
        public static SailorBoatProfile For(string classId)
        {
            if (string.Equals(classId, "hobie16", System.StringComparison.OrdinalIgnoreCase)) return Hobie16;
            if (string.Equals(classId, "corsairF27", System.StringComparison.OrdinalIgnoreCase)) return CorsairF27;
            return null;
        }
    }
}
