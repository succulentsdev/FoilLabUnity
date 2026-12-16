// WaterPreset.cs: every tunable of the water look (waves, surface and buffeting, whitecaps) in one serializable block, plus the
// Calm / Medium / Stormy factory values and a ScriptableObject wrapper for user-saved custom presets.
using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using FoilLab.Sim;

namespace FoilLab
{
    public enum WaterPresetKind { Calm, Medium, Stormy, Custom }

    [Serializable]
    public class WaterLook
    {
        [Header("Waves")]
        [Tooltip("Wind (kt) the sea is built for. 0 = follow the sailing wind.")]
        [Range(0f, 40f)] public float WindKt = 14f;
        [Range(0f, 4f)] public float SwellHeightM = 0.9f;
        [Range(20f, 250f)] public float SwellWavelengthM = 90f;
        [Range(0f, 1.5f)] public float Choppiness = 1.05f;
        [Range(5f, 90f)] public float DirectionalSpreadDeg = 50f;
        [Range(0.2f, 1f)] public float PeakSpreadFrac = 0.65f;
        [Range(0f, 1f)] public float CrossSwellWeight = 0.4f;
        [Range(-90f, 90f)] public float CrossSwellAngleDeg = 40f;
        [Range(-90f, 90f)] public float SwellAngleFromWindDeg = 0f;
        [Range(0.1f, 3f)] public float WindSeaScale = 1f;
        [Range(0f, 0.3f)] public float GroupAmp = 0.12f;

        [Header("Surface & Buffeting")]
        [Range(0f, 3f)] public float CapillaryStrength = 1f;
        [Range(0.3f, 3f)] public float CapillaryScale = 1.2f;
        [Range(0f, 3f)] public float CapillaryScroll = 0.6f;
        [Range(40f, 300f)] public float CapillaryFade = 110f;
        [Range(0f, 1f)] public float WindCouple = 0.25f;
        [Range(0f, 2f)] public float GustStrength = 0.8f;
        [Range(15f, 80f)] public float GustScale = 40f;
        [Range(0f, 2f)] public float SpecAA = 1f;
        [Range(0f, 0.01f)] public float RoughFloor = 0.0035f;
        [Range(0.5f, 1f)] public float MinSmooth = 0.8f;
        [Range(0.5f, 1f)] public float MaxSmooth = 0.92f;
        [Range(0.2f, 3f)] public float Turbidity = 1f;
        [Range(0f, 6f)] public float SSSIntensity = 1.6f;
        [Range(1f, 8f)] public float SSSPower = 3f;
        public Color SSSColor = new Color(0.05f, 0.45f, 0.35f, 1f);

        [Header("Whitecaps")]
        [Range(0f, 20f)] public float OnsetKt = 10f;
        [Range(0.5f, 5f)] public float ThresholdSigma = 1.8f;
        [Range(0f, 1f)] public float Coverage = 0.55f;
        [Range(10f, 120f)] public float BreakScale = 35f;
        [Range(1f, 8f)] public float LaceContrast = 3f;
        [Range(1f, 12f)] public float StreakLength = 4f;
        [Range(0.3f, 10f)] public float FoamDecaySec = 2.6f;
        [Range(0.1f, 0.4f)] public float FoamSmoothness = 0.22f;
        [Range(0f, 0.6f)] public float TrailOpacity = 0.3f;
        [Range(0, 2)] public int DebugMask = 0;

        public WaterLook Clone() => (WaterLook)MemberwiseClone();

        public static WaterLook Calm() => new WaterLook
        {
            WindKt = 6f, SwellHeightM = 0.35f, SwellWavelengthM = 60f, Choppiness = 0.7f, DirectionalSpreadDeg = 35f, PeakSpreadFrac = 0.55f,
            CrossSwellWeight = 0.25f, CrossSwellAngleDeg = 35f, SwellAngleFromWindDeg = 0f, WindSeaScale = 0.8f, GroupAmp = 0.12f,
            CapillaryStrength = 0.6f, CapillaryScale = 1.2f, CapillaryScroll = 0.6f, CapillaryFade = 110f, WindCouple = 0.15f,
            GustStrength = 1.2f, GustScale = 40f, SpecAA = 1f, RoughFloor = 0.002f, MinSmooth = 0.86f, MaxSmooth = 0.95f,
            Turbidity = 0.9f, SSSIntensity = 0.8f, SSSPower = 3f, SSSColor = new Color(0.05f, 0.45f, 0.35f, 1f),
            OnsetKt = 14f, ThresholdSigma = 4.5f, Coverage = 0f, BreakScale = 35f, LaceContrast = 3f, StreakLength = 3f,
            FoamDecaySec = 1.5f, FoamSmoothness = 0.25f, TrailOpacity = 0f, DebugMask = 0,
        };

        public static WaterLook Medium() => new WaterLook
        {
            WindKt = 14f, SwellHeightM = 1.07391f, SwellWavelengthM = 85f, Choppiness = 1.05f, DirectionalSpreadDeg = 50f, PeakSpreadFrac = 0.65f,
            CrossSwellWeight = 0.4f, CrossSwellAngleDeg = 40f, SwellAngleFromWindDeg = 0f, WindSeaScale = 1f, GroupAmp = 0.12f,
            CapillaryStrength = 1f, CapillaryScale = 1.2f, CapillaryScroll = 0.6f, CapillaryFade = 110f, WindCouple = 0.25f,
            GustStrength = 0.8f, GustScale = 40f, SpecAA = 1f, RoughFloor = 0.0035f, MinSmooth = 0.8f, MaxSmooth = 0.92f,
            Turbidity = 1f, SSSIntensity = 1.6f, SSSPower = 3f, SSSColor = new Color(0.05f, 0.45f, 0.35f, 1f),
            OnsetKt = 10f, ThresholdSigma = 1.8f, Coverage = 0.55f, BreakScale = 35f, LaceContrast = 3f, StreakLength = 4f,
            FoamDecaySec = 2.6f, FoamSmoothness = 0.22f, TrailOpacity = 0.3f, DebugMask = 0,
        };

        public static WaterLook Stormy() => new WaterLook
        {
            WindKt = 11.30435f, SwellHeightM = 1.94203f, SwellWavelengthM = 70f, Choppiness = 1.05f, DirectionalSpreadDeg = 50f, PeakSpreadFrac = 0.65f,
            CrossSwellWeight = 0.4f, CrossSwellAngleDeg = 40f, SwellAngleFromWindDeg = 0f, WindSeaScale = 1f, GroupAmp = 0.12f,
            CapillaryStrength = 1f, CapillaryScale = 1.2f, CapillaryScroll = 0.6f, CapillaryFade = 110f, WindCouple = 0.25f,
            GustStrength = 0.8f, GustScale = 40f, SpecAA = 1f, RoughFloor = 0.0035f, MinSmooth = 0.8f, MaxSmooth = 0.92f,
            Turbidity = 1f, SSSIntensity = 1.6f, SSSPower = 3f, SSSColor = new Color(0.05f, 0.45f, 0.35f, 1f),
            OnsetKt = 10f, ThresholdSigma = 1.8f, Coverage = 0.55f, BreakScale = 35f, LaceContrast = 3f, StreakLength = 4f,
            FoamDecaySec = 2.6f, FoamSmoothness = 0.22f, TrailOpacity = 0.3f, DebugMask = 0,
        };

        public static WaterLook For(WaterPresetKind k) => k == WaterPresetKind.Calm ? Calm() : k == WaterPresetKind.Stormy ? Stormy() : Medium();

        /// <summary>Maps the wave fields onto a sea-state parameter set (everything the sea layout depends on).</summary>
        public SeaStateParams ApplyTo(SeaStateParams p)
        {
            p.Choppiness = Choppiness;
            p.WindSpreadDeg = DirectionalSpreadDeg;
            p.PeakSpreadFrac = PeakSpreadFrac;
            p.CrossSwellEnergy = CrossSwellWeight;
            p.CrossSwellDeg = CrossSwellAngleDeg;
            p.WindSeaScale = WindSeaScale;
            p.GroupAmp = GroupAmp;
            if (SwellHeightM > 0.01f) p = p.WithSwell(SwellHeightM, SwellWavelengthM, SwellAngleFromWindDeg);
            else p.SwellHs = 0;
            return p;
        }

        /// <summary>The wave-layout fields as an array; compare two of these to know whether SetSeaState must run again.</summary>
        public float[] WaveKey() => new[] { WindKt, SwellHeightM, SwellWavelengthM, Choppiness, DirectionalSpreadDeg, PeakSpreadFrac,
            CrossSwellWeight, CrossSwellAngleDeg, SwellAngleFromWindDeg, WindSeaScale, GroupAmp };

        static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture) + "f";

        /// <summary>Paste-able C# object initializer with every value.</summary>
        public string ToCode()
        {
            var sb = new StringBuilder("new WaterLook\n{\n");
            void L(string n, float v) => sb.Append("    ").Append(n).Append(" = ").Append(F(v)).Append(",\n");
            L("WindKt", WindKt); L("SwellHeightM", SwellHeightM); L("SwellWavelengthM", SwellWavelengthM); L("Choppiness", Choppiness);
            L("DirectionalSpreadDeg", DirectionalSpreadDeg); L("PeakSpreadFrac", PeakSpreadFrac); L("CrossSwellWeight", CrossSwellWeight);
            L("CrossSwellAngleDeg", CrossSwellAngleDeg); L("SwellAngleFromWindDeg", SwellAngleFromWindDeg); L("WindSeaScale", WindSeaScale); L("GroupAmp", GroupAmp);
            L("CapillaryStrength", CapillaryStrength); L("CapillaryScale", CapillaryScale); L("CapillaryScroll", CapillaryScroll); L("CapillaryFade", CapillaryFade);
            L("WindCouple", WindCouple); L("GustStrength", GustStrength); L("GustScale", GustScale); L("SpecAA", SpecAA); L("RoughFloor", RoughFloor);
            L("MinSmooth", MinSmooth); L("MaxSmooth", MaxSmooth); L("Turbidity", Turbidity); L("SSSIntensity", SSSIntensity); L("SSSPower", SSSPower);
            sb.Append("    SSSColor = new Color(").Append(F(SSSColor.r)).Append(", ").Append(F(SSSColor.g)).Append(", ").Append(F(SSSColor.b)).Append(", ").Append(F(SSSColor.a)).Append("),\n");
            L("OnsetKt", OnsetKt); L("ThresholdSigma", ThresholdSigma); L("Coverage", Coverage); L("BreakScale", BreakScale); L("LaceContrast", LaceContrast);
            L("StreakLength", StreakLength); L("FoamDecaySec", FoamDecaySec); L("FoamSmoothness", FoamSmoothness); L("TrailOpacity", TrailOpacity);
            sb.Append("    DebugMask = ").Append(DebugMask).Append(",\n};");
            return sb.ToString();
        }

        public override string ToString() => ToCode();
    }

    /// <summary>User-saved custom water look (Create > FoilLab > Water Preset).</summary>
    [CreateAssetMenu(menuName = "FoilLab/Water Preset")]
    public sealed class WaterPreset : ScriptableObject
    {
        public WaterLook Look = WaterLook.Medium();
    }
}
