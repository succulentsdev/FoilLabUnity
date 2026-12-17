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
        internal static void Create()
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
              p.waveAmplitude = .8f; p.fogDensityScale = 1f; p.fogTint = C(.85f, .82f, .72f); p.fogTintAmount = .15f;
              p.startHour = 17.75f; });   // clear summer evening: sun ~32 deg up from the W (az ~271), full on Monte Baldo's west face; HDRP haze is VenueAtmosphere "garda"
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

            // VenueCatalog harbours (Tools/VenueBake). Fetch and shelter set the sea: San Diego's inner bay is protected flat water, the Solent's
            // wind-against-tide chop is short and steep, the Baltic in Kiel Fjord is short-fetch and brackish, Auckland's channel carries a
            // tidal chop under a fresh breeze, Newport's East Passage takes a moderate bay swell.
            P("Coastal_SanDiego", MapArchetype.CoastalBay, new[] { "sandiego" }, p =>
            { p.seaRegime = SeaRegime.Bay; p.climate = Sim.Weather.VenueClimate.Bay; p.utcOffsetHours = -7f;
              p.shallowTint = C(.08f, .55f, .55f); p.deepTint = C(.01f, .07f, .13f); p.clarity = 8; p.absorbRGB = new Vector3(1.7f, .38f, .22f);
              p.sssColor = C(.03f, .50f, .48f); p.sssIntensity = 1.1f; p.glintIntensity = 1.5f; p.glintSharpness = .88f; p.foamAmount = .8f;
              p.waveAmplitude = .6f; p.wavelengthScale = .9f; p.waveMode = WaveMode.Chop; p.fogDensityScale = .85f; p.fogTint = C(.88f, .85f, .78f); p.fogTintAmount = .12f; p.bloomThreshold = 1.25f; });
            P("Coastal_Auckland", MapArchetype.CoastalBay, new[] { "auckland" }, p =>
            { p.shallowTint = C(.10f, .52f, .48f); p.deepTint = C(.01f, .08f, .10f); p.clarity = 6; p.absorbRGB = new Vector3(1.7f, .45f, .30f);
              p.sssColor = C(.04f, .48f, .42f); p.sssIntensity = 1f; p.glintIntensity = 1.3f; p.glintSharpness = .85f; p.foamAmount = 1.2f; p.foamThreshold = .34f;
              p.waveAmplitude = 1f; p.wavelengthScale = .8f; p.waveMode = WaveMode.Chop; p.fogDensityScale = .7f; p.fogTint = C(.80f, .86f, .92f); p.fogTintAmount = .1f; });
            P("Coastal_Newport", MapArchetype.CoastalBay, new[] { "newport" }, p =>
            { p.shallowTint = C(.14f, .46f, .44f); p.deepTint = C(.02f, .08f, .10f); p.clarity = 5; p.absorbRGB = new Vector3(1.8f, .55f, .38f);
              p.sssColor = C(.06f, .42f, .38f); p.sssIntensity = .9f; p.glintIntensity = 1.1f; p.foamAmount = 1.05f;
              p.waveAmplitude = .9f; p.wavelengthScale = 1.1f; p.waveMode = WaveMode.Chop; p.fogDensityScale = 1.2f; p.fogTint = C(.78f, .82f, .86f); p.fogTintAmount = .2f; });
            P("Coastal_Solent", MapArchetype.CoastalBay, new[] { "solent" }, p =>
            { p.shallowTint = C(.22f, .45f, .36f); p.deepTint = C(.04f, .09f, .08f); p.clarity = 2.5f; p.absorbRGB = new Vector3(1.8f, .7f, .6f);
              p.sssColor = C(.12f, .40f, .30f); p.sssIntensity = .7f; p.glintIntensity = .8f; p.glintSharpness = .7f; p.foamAmount = 1.3f; p.foamThreshold = .32f;
              p.waveAmplitude = .9f; p.wavelengthScale = .75f; p.waveMode = WaveMode.Chop; p.fogDensityScale = 1.4f; p.fogTint = C(.74f, .77f, .80f); p.fogTintAmount = .3f; });
            P("Fjord_Kiel", MapArchetype.CoastalBay, new[] { "kiel" }, p =>
            { p.shallowTint = C(.16f, .42f, .40f); p.deepTint = C(.02f, .07f, .09f); p.clarity = 4; p.absorbRGB = new Vector3(1.8f, .6f, .45f);
              p.sssColor = C(.08f, .38f, .34f); p.sssIntensity = .8f; p.glintIntensity = .9f; p.foamAmount = 1f;
              p.waveAmplitude = .6f; p.wavelengthScale = .7f; p.waveMode = WaveMode.Chop; p.fogDensityScale = 1.1f; p.fogTint = C(.76f, .80f, .84f); p.fogTintAmount = .22f; });

            if (made > 0) { AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); Debug.Log($"[FoilLab] Created {made} map profile(s) in {Dir}"); }
        }
    }
}
