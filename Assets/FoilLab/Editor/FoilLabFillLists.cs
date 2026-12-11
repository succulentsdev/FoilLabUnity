// FoilLabFillLists.cs — FoilLab > Fill Lake and Map Lists (phase 7d-2e): fills the Inspector lists that take the baked data by hand, from Data/Baked:
//   Terrain Views + Environment View Lakes   (id, terrain-high-<id>, areas/<id>-near|mid|far.png, terrain-ground-<id>, landmarks/harbor-<id>)
//   Fantasy Map View                 Maps    (id, fantasy-<id>.bytes / .json / -wind.json / -anim.bytes / -look.json if there)
//   The Dreaming River ("dreaming-river", FantasyVoyage.Id) has no files of its own: it plays all ten Maps in FantasyVoyage.Order, so the menu offers it once every one of them is filled.
// Entries whose files are missing are left out. Undo-able; run again after a re-bake.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FoilLab
{
    public static class FoilLabFillLists
    {
        const string Root = "Assets/FoilLab/Data/Baked/";
        static readonly string[] Lakes = { "tahoe", "sfbay", "garda", "hoodriver", "ocean", "sydney", "goldengate", "r2ak", "sandiego", "auckland", "newport", "solent", "kiel" };
        static readonly string[] Maps =
        {
            "bioluminescent-trench", "sunken-megacity", "cloud-sea", "volcanic-caldera", "antarctic-labyrinth",
            "flooded-canopy", "prismatic-salt-flats", "astral-coral-reverie", "clockwork-lotus", "chromatic-mirage",
        };
        static TextAsset Ta(string rel) => AssetDatabase.LoadAssetAtPath<TextAsset>(Root + rel);

        static void Fill(Object target, string listName, List<Dictionary<string, TextAsset>> rows, List<string> ids)
        {
            var so = new SerializedObject(target); var arr = so.FindProperty(listName);
            if (arr == null) { Debug.LogWarning($"FoilLab: {target.GetType().Name} has no '{listName}' list"); return; }
            Undo.RecordObject(target, "Fill FoilLab list");
            arr.arraySize = rows.Count;
            for (int i = 0; i < rows.Count; i++)
            {
                var el = arr.GetArrayElementAtIndex(i); el.FindPropertyRelative("id").stringValue = ids[i];
                foreach (var kv in rows[i]) { var p = el.FindPropertyRelative(kv.Key); if (p != null) p.objectReferenceValue = kv.Value; }
            }
            so.ApplyModifiedProperties(); EditorUtility.SetDirty(target);
        }

        [MenuItem("FoilLab/Fill Lake and Map Lists")]
        public static void FillAll()
        {
            var rows = new List<Dictionary<string, TextAsset>>(); var ids = new List<string>();
            foreach (var id in Lakes)
            {
                var r = new Dictionary<string, TextAsset>
                {
                    ["bake"] = Ta($"terrain/terrain-high-{id}.bytes"), ["demNear"] = Ta($"areas/{id}-near.png.bytes"), ["demMid"] = Ta($"areas/{id}-mid.png.bytes"),
                    ["demFar"] = Ta($"areas/{id}-far.png.bytes"), ["ground"] = Ta($"terrain-ground-{id}.bytes"), ["landmarks"] = Ta($"landmarks/harbor-{id}.bytes"),
                };
                if (r["bake"] == null || r["demNear"] == null) continue;
                rows.Add(r); ids.Add(id);
            }
            int n = 0;
            var targets = new List<Object>(Object.FindObjectsByType<TerrainView>(FindObjectsInactive.Include, FindObjectsSortMode.None));   // the terrain and the landmarks instances
            targets.Add(Object.FindFirstObjectByType<EnvironmentView>(FindObjectsInactive.Include));
            foreach (var o in targets)
                if (o != null) { Fill(o, "lakes", rows, ids); n++; }
            var mrows = new List<Dictionary<string, TextAsset>>(); var mids = new List<string>();
            foreach (var id in Maps)
            {
                var r = new Dictionary<string, TextAsset> { ["bake"] = Ta($"fantasy/fantasy-{id}.bytes"), ["meta"] = Ta($"fantasy/fantasy-{id}.json"), ["wind"] = Ta($"fantasy/fantasy-{id}-wind.json"), ["anim"] = Ta($"fantasy/fantasy-{id}-anim.bytes"), ["look"] = Ta($"fantasy/fantasy-{id}-look.json") };   // look: the Ultra / Stylized uniforms (extract_fantasy_look.mjs)
                if (r["bake"] == null || r["meta"] == null) continue;
                mrows.Add(r); mids.Add(id);
            }
            var fv = Object.FindFirstObjectByType<FantasyMapView>(FindObjectsInactive.Include);
            if (fv != null) { Fill(fv, "maps", mrows, mids); n++; }
            int inRiver = 0; foreach (var id in FantasyVoyage.Order) if (mids.Contains(id)) inRiver++;
            Debug.Log($"FoilLab: The Dreaming River ({FantasyVoyage.Id}) {(inRiver == FantasyVoyage.Order.Length ? "is ready: all ten worlds are filled" : $"needs all ten worlds, {inRiver} are filled")}.");
            Debug.Log($"FoilLab: filled {rows.Count} lakes and {mrows.Count} maps on {n} component(s) in the open scene (save the scene).");
        }
    }
}
