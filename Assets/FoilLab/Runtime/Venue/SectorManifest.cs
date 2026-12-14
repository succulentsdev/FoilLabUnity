// SectorManifest.cs - per-sector manifest for the opt-in Gaussian-hybrid fallback layer. Mirrors Tools/VenueCapture/sector.schema.json
// (snake_case field names are deliberate so JsonUtility reads the same JSON the Python tools write). Unknown fields are ignored.
// "outputs" is free-form in the schema; only the keys the runtime layer reads are typed here.
using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FoilLab
{
    [Serializable]
    public sealed class SectorFrame
    {
        public string local = "ENU_m";
        public string vertical_datum;
        public float[] reconstruction_to_enu;
        /// <summary>Must be false: source geometry stays in ENU metres and venue scale is applied only at placement time.
        /// A true value means the data was already rescaled and would be scaled twice, so Validate rejects it (mirrors venue_capture.validate).</summary>
        public bool venue_scale_applied;
    }

    [Serializable]
    public sealed class SectorOutputs
    {
        public string mode_b_atlas;     // direct-projection texture page (B)
        public string mode_c_atlas;     // splat-assisted texture page (C)
        public string proxy_mesh;       // replacement geometry shared by B and C
    }

    [Serializable]
    public sealed class SectorManifest
    {
        public int schema = 1;
        public string venue;
        public string sector;
        public string state;
        public string distance_basis = "geographic_horizontal_m";
        public float[] range_m;
        public SectorFrame frame = new SectorFrame();
        public string source_ledger;
        public string camera_split;
        public string[] surface_ids = new string[0];
        public string training_revision;
        public string proxy_hash;
        public SectorOutputs outputs = new SectorOutputs();
        public string fallback;
        public string rights_status;
        public string validation_run;

        // States whose content may be shown by the runtime layer (baked output exists). Earlier states are not ready for release.
        static readonly string[] ReleaseStates = { "synthetic_fixture", "baked", "integrated", "validated" };

        static readonly Regex Slug = new Regex("^[a-z0-9_-]+$");

        public static SectorManifest FromJson(string json) =>
            string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<SectorManifest>(json);

        public string ToJson(bool pretty = false) => JsonUtility.ToJson(this, pretty);

        /// <summary>True when the manifest is usable. Mirrors the required rules of sector.schema.json; error says why not.</summary>
        public bool Validate(out string error)
        {
            if (schema != 1) { error = "schema must be 1"; return false; }
            if (string.IsNullOrEmpty(venue) || !Slug.IsMatch(venue)) { error = "venue must match ^[a-z0-9_-]+$"; return false; }
            if (string.IsNullOrEmpty(sector) || !Slug.IsMatch(sector)) { error = "sector must match ^[a-z0-9_-]+$"; return false; }
            if (distance_basis != "geographic_horizontal_m") { error = "distance_basis must be geographic_horizontal_m"; return false; }
            if (range_m == null || range_m.Length != 2 || range_m[0] < 0f || range_m[1] < range_m[0]) { error = "range_m must be [min,max] with 0 <= min <= max"; return false; }
            if (string.IsNullOrEmpty(fallback)) { error = "fallback is required"; return false; }
            if (surface_ids == null || surface_ids.Length == 0) { error = "surface_ids is empty"; return false; }
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var id in surface_ids)
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) { error = "surface_ids must be non-empty and unique"; return false; }
            if (frame == null || frame.local != "ENU_m") { error = "frame.local must be ENU_m"; return false; }
            if (frame.venue_scale_applied) { error = "frame.venue_scale_applied must be false (geometry stays in ENU metres)"; return false; }
            if (Array.IndexOf(ReleaseStates, state) < 0) { error = "state '" + state + "' is not ready for release"; return false; }
            if (rights_status != "cleared" && rights_status != "owned_synthetic") { error = "rights_status '" + rights_status + "' is not cleared for release"; return false; }
            error = null;
            return true;
        }
    }
}
