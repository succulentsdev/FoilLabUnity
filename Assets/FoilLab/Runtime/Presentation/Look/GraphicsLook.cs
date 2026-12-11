// GraphicsLook.cs — the live look-dev knobs behind the F4 Graphics Tuning Panel (GraphicsTuningPanel). One plain struct, so
// "Reset" is an assignment and "Copy" is one formatter. Water values are multipliers on the active map profile's own numbers
// (1 = the profile as authored), so one slider setting stays meaningful across maps; lighting, bloom and atmosphere values
// are absolute / offsets. SkyWeatherController reads the lighting, atmosphere and colour fields; the panel applies the water
// and bloom fields.
using System.Globalization;
using System.Text;

namespace FoilLab
{
    public struct GraphicsLook
    {
        // lighting & post
        public float exposureBias;       // EV offset on the metered exposure (+ brightens)
        public float sunMul;             // sun illuminance multiplier (the sky's sun and the shaders' main light)
        public float bloomIntensity, bloomThreshold;
        public float contrast, saturation;   // HDRP colour adjustments, -100..100
        // water (multipliers unless noted)
        public float reflMul, glintMul, roughMul, distRough;   // reflection (Fresnel) strength, sun glint, _SubPixelRough, far roughness (absolute)
        public float grazeReflect;       // grazing-angle Fresnel scale (absolute, _GrazeReflect)
        public float detailMul, detailFade;   // detail normal strength (x), detail fade distance (m, absolute)
        public float deepBright, absorbMul;   // deep colour brightness (x), absorption (x: >1 = murkier)
        // clouds & atmosphere
        public float cloudCoverage, cloudDensity;   // -1 = the weather's own (auto), else 0..1
        public float erosionMul, fogMul;     // cloud erosion / crispness (x), fog + horizon haze density (x)

        public static GraphicsLook Baseline => new GraphicsLook
        {
            exposureBias = 0f, sunMul = 1f, bloomIntensity = 0.15f, bloomThreshold = 1.8f, contrast = 0f, saturation = 0f,
            reflMul = 1f, glintMul = 1f, roughMul = 1f, distRough = 1f, grazeReflect = 0.6f, detailMul = 1f, detailFade = 120f,
            deepBright = 1f, absorbMul = 1f,
            cloudCoverage = -1f, cloudDensity = -1f, erosionMul = 1f, fogMul = 1f,
        };

        /// <summary>A paste-back block: JSON, then the same numbers as a C# initializer.</summary>
        public string Format(double localHours, string map)
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(1024);
            sb.Append("{\n  \"map\": \"").Append(map).Append("\",\n  \"timeOfDayHours\": ").Append(localHours.ToString("0.00", c));
            void J(string k, float v) => sb.Append(",\n  \"").Append(k).Append("\": ").Append(v.ToString("0.###", c));
            J("exposureBiasEV", exposureBias); J("sunMultiplier", sunMul); J("bloomIntensity", bloomIntensity); J("bloomThreshold", bloomThreshold);
            J("contrast", contrast); J("saturation", saturation);
            J("reflectionMul", reflMul); J("glintMul", glintMul); J("subPixelRoughMul", roughMul); J("distanceRoughness", distRough);
            J("grazingFresnelScale", grazeReflect); J("detailNormalMul", detailMul); J("detailFadeDistM", detailFade);
            J("deepBrightnessMul", deepBright); J("absorptionMul", absorbMul);
            J("cloudCoverage", cloudCoverage); J("cloudDensity", cloudDensity); J("cloudErosionMul", erosionMul); J("fogHazeMul", fogMul);
            sb.Append("\n}\n\n// C#:\nnew GraphicsLook { ");
            void C(string k, float v, bool last = false) => sb.Append(k).Append(" = ").Append(v.ToString("0.###", c)).Append("f").Append(last ? " };" : ", ");
            C("exposureBias", exposureBias); C("sunMul", sunMul); C("bloomIntensity", bloomIntensity); C("bloomThreshold", bloomThreshold);
            C("contrast", contrast); C("saturation", saturation); C("reflMul", reflMul); C("glintMul", glintMul); C("roughMul", roughMul);
            C("distRough", distRough); C("grazeReflect", grazeReflect); C("detailMul", detailMul); C("detailFade", detailFade);
            C("deepBright", deepBright); C("absorbMul", absorbMul); C("cloudCoverage", cloudCoverage); C("cloudDensity", cloudDensity);
            C("erosionMul", erosionMul); C("fogMul", fogMul, true);
            return sb.ToString();
        }
    }
}
