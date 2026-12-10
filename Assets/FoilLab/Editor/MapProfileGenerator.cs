// MapProfileGenerator.cs — creates the geographic MapEnvironmentProfile assets once (never overwrites tuned ones).
// Menu: Foil Lab / Create Map Profiles. Also runs after a script reload when Resources/MapProfiles is empty.
using System.IO;
using FoilLab.Sim;
using UnityEditor;
using UnityEngine;

namespace FoilLab
{
    static class MapProfileGenerator
    {
        const string Dir = "Assets/FoilLab/Resources/MapProfiles";

        [InitializeOnLoadMethod]
        static void Auto() { EditorApplication.delayCall += () => { if (!Directory.Exists(Dir) || Directory.GetFiles(Dir, "*.asset").Length == 0) Create(); }; }

        [MenuItem("Foil Lab/Create Map Profiles")]
        static void Create()
        {
            Directory.CreateDirectory(Dir);
            int made = 0;
            void P(string name, MapArchetype a, string[] ids, System.Action<MapEnvironmentProfile> set)
            {
                var path = $"{Dir}/{name}.asset";
                if (File.Exists(path)) return;
                var p = ScriptableObject.CreateInstance<MapEnvironmentProfile>();
                p.name = name; p.archetype = a; p.mapIds = ids; set(p);
                AssetDatabase.CreateAsset(p, path); made++;
            }
            Color C(float r, float g, float b) => new Color(r, g, b);

            P("Alpine_Tahoe", MapArchetype.AlpineLake, new[] { "tahoe" }, p =>
            { p.shallowTint = C(.10f, .70f, .62f); p.deepTint = C(.005f, .09f, .16f); p.clarity = 22; p.absorbRGB = new Vector3(1.5f, .25f, .15f);
              p.sssColor = C(.02f, .70f, .50f); p.sssIntensity = 1.4f; p.glintIntensity = 1f; p.glintSharpness = .85f; p.foamAmount = .7f;
              p.waveAmplitude = .5f; p.waveMode = WaveMode.Chop; p.fogDensityScale = .6f; p.bloomThreshold = 1.3f; });
            P("Alpine_CoeurdAlene", MapArchetype.AlpineLake, new[] { "cda" }, p =>
            { p.shallowTint = C(.10f, .55f, .48f); p.deepTint = C(.01f, .10f, .12f); p.clarity = 12; p.absorbRGB = new Vector3(1.6f, .30f, .22f);
              p.sssColor = C(.03f, .55f, .40f); p.sssIntensity = 1.1f; p.foamAmount = .8f; p.waveAmplitude = .55f; p.fogDensityScale = .8f; });
            P("Coastal_SFBay", MapArchetype.CoastalBay, new[] { "sfbay" }, p =>
            { p.shallowTint = C(.20f, .50f, .46f); p.deepTint = C(.03f, .09f, .10f); p.clarity = 3.5f; p.absorbRGB = new Vector3(1.8f, .6f, .5f);
              p.sssColor = C(.10f, .45f, .35f); p.sssIntensity = .8f; p.glintIntensity = .7f; p.glintSharpness = .7f; p.foamAmount = 1.1f;
              p.waveAmplitude = 1f; p.fogDensityScale = 1.6f; p.fogTint = C(.72f, .78f, .80f); p.fogTintAmount = .25f; });
            P("Mediterranean_Garda", MapArchetype.WarmInlandSea, new[] { "garda" }, p =>
            { p.shallowTint = C(.05f, .62f, .72f); p.deepTint = C(.003f, .06f, .20f); p.clarity = 16; p.absorbRGB = new Vector3(1.7f, .30f, .12f);
              p.sssColor = C(.02f, .50f, .70f); p.sssIntensity = 1.3f; p.glintIntensity = 1.8f; p.glintSharpness = .9f; p.foamAmount = .9f;
              p.waveAmplitude = .8f; p.fogDensityScale = 1f; p.fogTint = C(.85f, .82f, .72f); p.fogTintAmount = .15f; });
            P("RiverGorge_HoodRiver", MapArchetype.RiverGorge, new[] { "hoodriver" }, p =>
            { p.shallowTint = C(.25f, .45f, .38f); p.deepTint = C(.04f, .09f, .09f); p.clarity = 3f; p.absorbRGB = new Vector3(1.7f, .7f, .6f);
              p.sssColor = C(.15f, .40f, .30f); p.sssIntensity = .7f; p.glintIntensity = 1.2f; p.foamAmount = 1.3f; p.waveAmplitude = 1.2f; p.fogDensityScale = .7f; });
            P("Coastal_Sydney", MapArchetype.CoastalBay, new[] { "sydney" }, p =>
            { p.shallowTint = C(.08f, .55f, .58f); p.deepTint = C(.01f, .07f, .14f); p.clarity = 9; p.absorbRGB = new Vector3(1.7f, .4f, .25f);
              p.sssColor = C(.03f, .50f, .50f); p.sssIntensity = 1.1f; p.glintIntensity = 1.4f; p.glintSharpness = .85f; p.foamAmount = 1.1f;
              p.waveAmplitude = 1f; p.fogDensityScale = .9f; p.fogTint = C(.82f, .84f, .86f); p.fogTintAmount = .12f; });
            P("Coastal_GoldenGate", MapArchetype.CoastalBay, new[] { "goldengate" }, p =>
            { p.shallowTint = C(.20f, .50f, .46f); p.deepTint = C(.03f, .09f, .10f); p.clarity = 4f; p.absorbRGB = new Vector3(1.8f, .6f, .5f);
              p.sssColor = C(.10f, .45f, .35f); p.sssIntensity = .8f; p.glintIntensity = .7f; p.glintSharpness = .7f; p.foamAmount = 1.3f;
              p.waveAmplitude = 1.3f; p.fogDensityScale = 1.9f; p.fogTint = C(.74f, .79f, .82f); p.fogTintAmount = .32f; });
            P("Fjord_R2AK", MapArchetype.CoastalBay, new[] { "r2ak" }, p =>
            { p.shallowTint = C(.12f, .40f, .38f); p.deepTint = C(.01f, .06f, .08f); p.clarity = 7; p.absorbRGB = new Vector3(1.8f, .5f, .35f);
              p.sssColor = C(.06f, .38f, .32f); p.sssIntensity = .8f; p.glintIntensity = .8f; p.foamAmount = 1f; p.waveAmplitude = .9f;
              p.fogDensityScale = 1.5f; p.fogTint = C(.70f, .76f, .80f); p.fogTintAmount = .3f; });
            P("OpenOcean_Template", MapArchetype.OpenOcean, new[] { "ocean" }, p =>
            { p.shallowTint = C(.05f, .30f, .45f); p.deepTint = C(.002f, .02f, .08f); p.clarity = 28; p.absorbRGB = new Vector3(1.8f, .35f, .10f);
              p.sssColor = C(.02f, .35f, .55f); p.sssIntensity = 1.2f; p.glintIntensity = 1.2f; p.foamAmount = 1.8f; p.waveAmplitude = 2f;
              p.fogDensityScale = 1.4f; p.fogTint = C(.70f, .76f, .82f); p.fogTintAmount = .3f; });

            if (made > 0) { AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); Debug.Log($"[FoilLab] Created {made} map profile(s) in {Dir}"); }
        }
    }
}
