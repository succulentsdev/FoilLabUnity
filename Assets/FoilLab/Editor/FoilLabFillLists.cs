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
        static bool Exists(string rel) => System.IO.File.Exists(System.IO.Path.Combine(Application.dataPath, "FoilLab/Data/Baked", rel));

        static void FillPaths(Object target, string listName, List<Dictionary<string, string>> rows, List<string> ids)
        {
            var so = new SerializedObject(target); var arr = so.FindProperty(listName);
            if (arr == null) { Debug.LogWarning($"FoilLab: {target.GetType().Name} has no '{listName}' list"); return; }
            Undo.RecordObject(target, "Fill FoilLab list");
            arr.arraySize = rows.Count;
            for (int i = 0; i < rows.Count; i++)
            {
                var el = arr.GetArrayElementAtIndex(i); el.FindPropertyRelative("id").stringValue = ids[i];
                foreach (var kv in rows[i])
                {
                    var assetP = el.FindPropertyRelative(kv.Key);
                    if (assetP != null) assetP.objectReferenceValue = null;
                    var pathP = el.FindPropertyRelative(kv.Key + "Path");
                    if (pathP != null) pathP.stringValue = kv.Value ?? "";
                }
            }
            so.ApplyModifiedProperties(); EditorUtility.SetDirty(target);
        }

        [MenuItem("FoilLab/Fill Lake and Map Lists")]
        public static void FillAll()
        {
            var rows = new List<Dictionary<string, string>>(); var ids = new List<string>();
            foreach (var id in Lakes)
            {
                string bake = $"terrain/terrain-high-{id}.bytes", demNear = $"areas/{id}-near.png.bytes", demMid = $"areas/{id}-mid.png.bytes",
                    demFar = $"areas/{id}-far.png.bytes", ground = $"terrain-ground-{id}.bytes", lm = $"landmarks/harbor-{id}.bytes";
                if (!Exists(bake) || !Exists(demNear)) continue;
                rows.Add(new Dictionary<string, string>
                {
                    ["bake"] = bake, ["demNear"] = demNear, ["demMid"] = Exists(demMid) ? demMid : "",
                    ["demFar"] = Exists(demFar) ? demFar : "", ["ground"] = Exists(ground) ? ground : "", ["landmarks"] = Exists(lm) ? lm : "",
                });
                ids.Add(id);
            }
            int n = 0;
            foreach (var tv in Object.FindObjectsByType<TerrainView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var so = new SerializedObject(tv);
                bool isLandmarks = so.FindProperty("demNear").objectReferenceValue == null && string.IsNullOrEmpty(so.FindProperty("demNearPath").stringValue);
                if (isLandmarks) FillPaths(tv, "lakes", new List<Dictionary<string, string>>(), new List<string>());
                else FillPaths(tv, "lakes", rows, ids);
                n++;
            }
            var ev = Object.FindFirstObjectByType<EnvironmentView>(FindObjectsInactive.Include);
            if (ev != null) { FillPaths(ev, "lakes", new List<Dictionary<string, string>>(), new List<string>()); n++; }
            var mrows = new List<Dictionary<string, string>>(); var mids = new List<string>();
            foreach (var id in Maps)
            {
                string bake = $"fantasy/fantasy-{id}.bytes", meta = $"fantasy/fantasy-{id}.json", wind = $"fantasy/fantasy-{id}-wind.json",
                    anim = $"fantasy/fantasy-{id}-anim.bytes", look = $"fantasy/fantasy-{id}-look.json";
                if (!Exists(bake) || !Exists(meta)) continue;
                mrows.Add(new Dictionary<string, string>
                {
                    ["bake"] = bake, ["meta"] = meta, ["wind"] = Exists(wind) ? wind : "",
                    ["anim"] = Exists(anim) ? anim : "", ["look"] = Exists(look) ? look : "",
                });
                mids.Add(id);
            }
            var fv = Object.FindFirstObjectByType<FantasyMapView>(FindObjectsInactive.Include);
            if (fv != null) { FillPaths(fv, "maps", mrows, mids); n++; }
            int inRiver = 0; foreach (var id in FantasyVoyage.Order) if (mids.Contains(id)) inRiver++;
            Debug.Log($"FoilLab: The Dreaming River ({FantasyVoyage.Id}) {(inRiver == FantasyVoyage.Order.Length ? "is ready: all ten worlds are filled" : $"needs all ten worlds, {inRiver} are filled")}.");
            Debug.Log($"FoilLab: filled {rows.Count} lakes and {mrows.Count} maps on {n} component(s) in the open scene (save the scene).");
        }
    }
}
