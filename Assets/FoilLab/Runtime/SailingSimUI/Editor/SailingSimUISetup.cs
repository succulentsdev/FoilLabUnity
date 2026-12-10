// SailingSimUISetup.cs - editor shortcuts under  SailingSim > UI :
//   1. Create Sample Profiles      : 5 boats + 3 venues (placeholder stats/art) in Assets/SailingSimUI_Samples
//   2. Build Main Menu Scene Objects: showroom camera, sun, ShowroomController, MainMenuController - wired to every
//                                     BoatProfileSO / VenueProfileSO found in the project
//   3. Add HUD + Pause To Scene    : SailingHUDController + PauseMenuController (+ FoilLab adapter if present)
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SailingSim.UI.EditorTools
{
    public static class SailingSimUISetup
    {
        const string SampleDir = "Assets/SailingSimUI_Samples";

        // ------------------------------------------------------------------ 1. samples
        [MenuItem("SailingSim/UI/1 - Create Sample Profiles")]
        public static void CreateSamples()
        {
            if (!AssetDatabase.IsValidFolder(SampleDir)) AssetDatabase.CreateFolder("Assets", "SailingSimUI_Samples");

            // id, name, class, desc, speed, agility, stability, difficulty, kt, length, crew, foils
            Boat("ilca", "ILCA 7", "Single-handed dinghy", "The honest classic. Hike hard, read the shifts, and learn what trim feels like with nothing between you and the water.", 3.5f, 6.5f, 6.5f, 3.0f, 10, 4.23f, 1, false);
            Boat("49er", "49er", "High-performance skiff", "Twin-trapeze speed machine. Fast, wet and unforgiving - every gust is a decision.", 6.5f, 7.5f, 3.5f, 7.5f, 22, 4.99f, 2, false);
            Boat("nacra17", "Nacra 17", "Foiling mixed catamaran", "Olympic foiling cat. Skim, lift, and fly on twin curved foils - stay on the foil and the speed is addictive.", 7.5f, 7.0f, 4.5f, 8.0f, 28, 5.25f, 2, true);
            Boat("ac40", "AC40", "America's Cup foiler", "One-design match racer that sits on its foils at twice the wind speed. Big loads, big rewards.", 9.0f, 5.5f, 5.0f, 9.0f, 45, 12.0f, 5, true);
            Boat("f50", "F50", "SailGP wingsail catamaran", "Rigid-wing 50 footer, the fastest thing on the circuit. Precision or consequences.", 9.5f, 5.0f, 4.0f, 9.5f, 50, 15.0f, 5, true);

            Venue("sf-bay", "San Francisco Bay", "California, USA", VenueDifficulty.Hard, WindProfile.Fresh, 20, 250, 0.9f, 14, new Color(0.05f, 0.24f, 0.34f), new Color(0.50f, 0.68f, 0.86f));
            Venue("hauraki", "Hauraki Gulf", "Auckland, New Zealand", VenueDifficulty.Medium, WindProfile.Shifty, 14, 225, 0.5f, 15.5f, new Color(0.04f, 0.30f, 0.40f), new Color(0.52f, 0.72f, 0.90f));
            Venue("garda", "Lake Garda", "Italy", VenueDifficulty.Easy, WindProfile.Moderate, 11, 180, 0.2f, 12, new Color(0.06f, 0.36f, 0.46f), new Color(0.60f, 0.78f, 0.92f));

            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log("[SailingSim UI] Sample profiles created in " + SampleDir);
        }

        static void Boat(string id, string name, string cls, string desc, float spd, float agi, float sta, float dif, float kt, float len, int crew, bool foils)
        {
            string path = SampleDir + "/Boat_" + id + ".asset";
            var b = AssetDatabase.LoadAssetAtPath<BoatProfileSO>(path);
            if (b != null) return;      // never overwrite edited samples
            b = ScriptableObject.CreateInstance<BoatProfileSO>();
            b.id = id; b.displayName = name; b.className = cls; b.description = desc;
            b.topSpeed = spd; b.agility = agi; b.stability = sta; b.difficulty = dif;
            b.topSpeedKnots = kt; b.lengthMeters = len; b.crew = crew; b.hasFoils = foils;
            b.cameraDistance = Mathf.Lerp(8f, 22f, Mathf.InverseLerp(4f, 15f, len));
            b.cameraTargetHeight = Mathf.Lerp(1.2f, 3.2f, Mathf.InverseLerp(4f, 15f, len));
            b.modelScale = Mathf.Lerp(1f, 2.6f, Mathf.InverseLerp(4f, 15f, len));
            AssetDatabase.CreateAsset(b, path);
        }

        static void Venue(string id, string name, string loc, VenueDifficulty d, WindProfile w, float kt, float dir, float wave, float tod, Color water, Color sky)
        {
            string path = SampleDir + "/Venue_" + id + ".asset";
            if (AssetDatabase.LoadAssetAtPath<VenueProfileSO>(path) != null) return;
            var v = ScriptableObject.CreateInstance<VenueProfileSO>();
            v.id = id; v.displayName = name; v.location = loc; v.difficulty = d; v.windProfile = w;
            v.windKnots = kt; v.windDirectionDeg = dir; v.waveHeightM = wave; v.timeOfDay = tod; v.waterColor = water; v.skyColor = sky;
            AssetDatabase.CreateAsset(v, path);
        }

        // ------------------------------------------------------------------ 2. menu scene
        [MenuItem("SailingSim/UI/2 - Build Main Menu Scene Objects")]
        public static void BuildMenuScene()
        {
            if (FindAssets<BoatProfileSO>().Count == 0) CreateSamples();
            var boats = FindAssets<BoatProfileSO>(); var venues = FindAssets<VenueProfileSO>();

            var cam = UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (cam == null)
            {
                var go = new GameObject("ShowroomCamera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
                cam = go.GetComponent<Camera>();
                Undo.RegisterCreatedObjectUndo(go, "Create showroom camera");
            }
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.45f, 0.65f, 0.85f); cam.fieldOfView = 38f; cam.allowHDR = true;
            cam.transform.position = new Vector3(0, 3, -9);

            Light sun = null;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var go = new GameObject("Sun", typeof(Light)); sun = go.GetComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
                Undo.RegisterCreatedObjectUndo(go, "Create sun");
            }

            var showroomGo = new GameObject("Showroom", typeof(BoatShowroomController));
            Undo.RegisterCreatedObjectUndo(showroomGo, "Create showroom");
            var showroom = showroomGo.GetComponent<BoatShowroomController>();
            var so = new SerializedObject(showroom);
            so.FindProperty("showroomCamera").objectReferenceValue = cam;
            so.FindProperty("sun").objectReferenceValue = sun;
            so.ApplyModifiedPropertiesWithoutUndo();

            var menuGo = new GameObject("MainMenu", typeof(MainMenuController));
            Undo.RegisterCreatedObjectUndo(menuGo, "Create main menu");
            var mso = new SerializedObject(menuGo.GetComponent<MainMenuController>());
            mso.FindProperty("showroom").objectReferenceValue = showroom;
            SetArray(mso.FindProperty("boats"), boats); SetArray(mso.FindProperty("venues"), venues);
            mso.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(menuGo.scene);
            Selection.activeGameObject = menuGo;
            Debug.Log("[SailingSim UI] Menu built: " + boats.Count + " boats, " + venues.Count + " venues. Press Play. Set 'Fallback Game Scene' on MainMenu to enable SAIL.");
        }

        // ------------------------------------------------------------------ 3. HUD + pause
        [MenuItem("SailingSim/UI/3 - Add HUD + Pause To Scene")]
        public static void AddHud()
        {
            var go = new GameObject("SailingUI", typeof(SailingHUDController), typeof(PauseMenuController));
            Undo.RegisterCreatedObjectUndo(go, "Create sailing UI");

            Type adapterType = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                adapterType = asm.GetType("SailingSim.UI.Bridge.FoilLabHudAdapter");
                if (adapterType != null) break;
            }
            if (adapterType != null)
            {
                var adapter = go.AddComponent(adapterType);
                var hso = new SerializedObject(go.GetComponent<SailingHUDController>());
                hso.FindProperty("dataSource").objectReferenceValue = adapter;
                hso.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
            Debug.Log("[SailingSim UI] HUD + Pause added" + (adapterType != null ? " with FoilLabHudAdapter." : " (demo data until you assign a Data Source)."));
        }

        // ------------------------------------------------------------------ helpers
        static List<T> FindAssets<T>() where T : UnityEngine.Object
        {
            var list = new List<T>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) list.Add(a);
            }
            list.Sort((x, y) => string.CompareOrdinal(AssetDatabase.GetAssetPath(x), AssetDatabase.GetAssetPath(y)));
            return list;
        }

        static void SetArray<T>(SerializedProperty prop, List<T> items) where T : UnityEngine.Object
        {
            prop.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }
    }
}
