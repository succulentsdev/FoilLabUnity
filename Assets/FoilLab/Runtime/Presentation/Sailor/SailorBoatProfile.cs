// SailorBoatProfile.cs — per-boat crew anchors for the rigged sailor, in the boat's web frame (+x bow, +y up, +z starboard), written
// for the starboard side and mirrored in z for port. Small cats (Hobie 16) take seat / feet / harness from CatamaranCrewModel and only
// need heights here; the F-27 seats its helm on the cockpit coaming with feet on the sole (measured from the corsair-f27 glb).
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public sealed class SailorBoatProfile
    {
        public string ClassId;
        public bool SmallCat;              // feet, harness hook and lateral position come from CatamaranCrewModel
        public float SeatAboveTramp = 0.05f, HikeAboveTramp = 0.05f, HikeOutboardOfRail = 0.06f;   // small cats, m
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
            SheetAnchor = new Vector3(-1.58f, 0.80f, 0f),     // cleat at the centre of the rear beam, on the trampoline's back edge (glb Trampoline x -1.5, beam top y ~0.74)
            LookAt = new Vector3(2.6f, 1.6f, 0f),
        };

        // Nacra 17 (nacra-17 glb, waterlineY 0.12): trampoline top y 0.37 and hull top y 0.36 + 0.12. The glb has no tiller extension node (just the crossbar), so
        // the helm keeps his hand on the sheet and the crossbar; the sheet leads from the rear beam.
        static readonly SailorBoatProfile Nacra17 = new SailorBoatProfile
        {
            ClassId = "nacra17", SmallCat = true,
            TrampY = 0.49f, HullTopY = 0.48f,
            SheetAnchor = new Vector3(-2.10f, 0.70f, 0f),
            LookAt = new Vector3(2.8f, 2.0f, 0f),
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


        // ---- the rest of the fleet. Numbers are boat-local metres (web frame, +x bow, y above the keel line = glb y + the glb's waterlineY), read from each
        // model's mesh bounds (StreamingAssets/boats/<slug>/model.glb); no glb has a usable tiller-extension node, so the helm only follows the sheet.
        static SailorBoatProfile Seat(string id, float xMin, float xMax, float hipY, float seatZ, float hikeZ, float feetY, float feetZ, float feetAhead,
            Vector3 sheet, Vector3 look, float hikeLean = 1f) => new SailorBoatProfile
        {
            ClassId = id, SmallCat = false, HipXRange = new Vector2(xMin, xMax), SeatHipY = hipY, SeatHipZ = seatZ, HikeHipZ = hikeZ,
            FeetY = feetY, FeetZ = feetZ, FeetAhead = feetAhead, SheetAnchor = sheet, LookAt = look, HikeLean = hikeLean,
        };

        static readonly Dictionary<string, SailorBoatProfile> Fleet = new Dictionary<string, SailorBoatProfile>(System.StringComparer.OrdinalIgnoreCase)
        {
            // dinghies and skiffs: hip on the deck, hiked over the gunwale / wing
            { "ilca",       Seat("ilca",       -0.85f, -0.25f, 0.55f, 0.25f, 0.72f, 0.30f, 0.22f, 0.45f, new Vector3(-0.9f, 0.55f, 0f), new Vector3(2.4f, 1.8f, 0f)) },
            { "49er",       Seat("49er",       -1.30f, -0.45f, 0.70f, 0.55f, 1.35f, 0.50f, 0.95f, 0.30f, new Vector3(-1.2f, 0.75f, 0f), new Vector3(3.0f, 2.2f, 0f)) },
            { "skiff18",    Seat("skiff18",    -1.60f, -0.50f, 0.95f, 0.50f, 1.95f, 0.60f, 1.35f, 0.30f, new Vector3(-1.4f, 0.85f, 0f), new Vector3(3.2f, 2.0f, 0f)) },
            { "moth",       Seat("moth",       -1.05f, -0.40f, 0.85f, 0.25f, 0.95f, 0.45f, 0.15f, 0.50f, new Vector3(-1.1f, 0.75f, 0f), new Vector3(1.8f, 1.6f, 0f)) },
            { "persico69f", Seat("persico69f", -2.60f, -0.90f, 0.95f, 0.55f, 1.60f, 0.80f, 1.10f, 0.35f, new Vector3(-2.2f, 0.80f, 0f), new Vector3(3.5f, 2.5f, 0f)) },
            // big boats: the helm and trimmers seated at the cockpit / on the tramp, hiking only a little
            { "imoca",      Seat("imoca",      -7.30f, -6.00f, 2.05f, 0.95f, 1.25f, 1.70f, 0.40f, 0.30f, new Vector3(-6.0f, 2.00f, 0f), new Vector3(8.0f, 3.5f, 0f), 0.3f) },
            { "ac40",       Seat("ac40",       -2.60f, -1.20f, 0.90f, 0.65f, 1.00f, 0.42f, 0.45f, 0.30f, new Vector3(-1.6f, 0.80f, 0f), new Vector3(5.0f, 2.0f, 0f), 0.3f) },
            { "ac75",       Seat("ac75",       -3.50f, -1.00f, 1.75f, 1.00f, 1.50f, 1.15f, 0.90f, 0.30f, new Vector3(-1.5f, 1.60f, 0f), new Vector3(8.0f, 3.0f, 0f), 0.3f) },
            { "ac72",       Seat("ac72",       -5.00f, -1.50f, 1.75f, 1.20f, 2.60f, 1.60f, 1.00f, 0.30f, new Vector3(-3.0f, 1.60f, 0f), new Vector3(9.0f, 3.0f, 0f), 0.5f) },
            { "ac50",       Seat("ac50",       -3.50f, -1.00f, 1.40f, 1.50f, 3.00f, 1.20f, 1.30f, 0.30f, new Vector3(-2.5f, 1.30f, 0f), new Vector3(7.0f, 3.0f, 0f), 0.5f) },
            { "f50",        Seat("f50",        -3.50f, -1.00f, 1.15f, 1.50f, 3.00f, 0.95f, 1.30f, 0.30f, new Vector3(-2.5f, 1.05f, 0f), new Vector3(7.0f, 3.0f, 0f), 0.5f) },
            { "gitana17",   Seat("gitana17",   -9.00f, -6.00f, 3.30f, 1.00f, 3.00f, 3.08f, 0.80f, 0.30f, new Vector3(-8.0f, 3.20f, 0f), new Vector3(12.0f, 5.0f, 0f), 0.3f) },
            { "jclass",     Seat("jclass",     -17.0f, -15.0f, 3.30f, 0.60f, 1.40f, 2.90f, 0.30f, 0.30f, new Vector3(-15.5f, 3.30f, 0f), new Vector3(15.0f, 5.0f, 0f), 0.2f) },
        };

        /// <summary>The profile for a boat class, or null (the boat keeps its existing crew drawing).</summary>
        public static SailorBoatProfile For(string classId)
        {
            if (string.Equals(classId, "hobie16", System.StringComparison.OrdinalIgnoreCase)) return Hobie16;
            if (classId != null && Fleet.TryGetValue(classId, out var f)) return f;
            if (string.Equals(classId, "nacra17", System.StringComparison.OrdinalIgnoreCase)) return Nacra17;
            if (string.Equals(classId, "corsairF27", System.StringComparison.OrdinalIgnoreCase)) return CorsairF27;
            return null;
        }
    }
}
