// Attached pressure wave in web coordinates. The wake texture carries the
// waves left behind. Return elevation, horizontal gradient and breaking foam.
float _FLBowCount;
float4 _FLBowData[9]; // three rows per wet hull, packed by EnvironmentView

// The foam collar is shaded separately. There is no independent collar displacement.
float4 FL_Collar(float2 pointXZ) { return 0; }

float4 FL_Bow(float2 pointXZ)
{
    float4 result = 0;
    [loop] for (int h = 0; h < (int)_FLBowCount; ++h)
    {
        float4 pose = _FLBowData[3*h];
        float4 shape = _FLBowData[3*h+1];
        float2 delta = pointXZ - pose.xy;
        float2 rightDir = float2(-pose.w, pose.z);
        float aft = -dot(delta, pose.zw);
        float across = dot(delta, rightDir);
        float runM = shape.x, width = shape.w;
        [branch] if (runM <= 0.0 || width <= 0.0 || aft <= -width || aft >= runM ||
            abs(across) > shape.y + shape.z * runM + 3.5 * width) continue;

        // Round the ridge through the stem to keep its shading slope continuous.
        float stemHalfWidth = min(0.5 * width, 0.08 * runM);
        float stemBlend = saturate(0.5 + 0.5 * aft / stemHalfWidth);
        float ridgeAft = max(aft - stemHalfWidth, 0.0) + stemHalfWidth * stemBlend * stemBlend;
        float bend = exp(-4.0 * ridgeAft / runM);
        // Divergence begins after the sampled entry, with a continuous derivative.
        // Match BowEntry.CrestOffset so spray and displacement share the same lip.
        float station = _FLBowData[3*h+2].w;
        float freeRun = max(0.0, ridgeAft - station);
        float ratio = freeRun / max(1e-5, ridgeAft);
        float ridge = shape.y * (1.0 - bend) + shape.z * freeRun * ratio;
        float dr = (4.0 * shape.y * bend / runM + shape.z * ratio * (2.0 - ratio)) * stemBlend;
        // Smooth the port/starboard load through the centerline.
        float radius = sqrt(across*across + 0.01*width*width);
        float side = across / radius;
        float2 heights = _FLBowData[3*h+2].xy;
        // A crest slam at the stem (0..1, BowCoupling) opens the breaking lip for a moment;
        // at steady speed it stays a thin, part-covered lip, never a white blanket.
        float lace = lerp(0.7, 1.0, saturate(_FLBowData[3*h+2].z));
        float peak = lerp(heights.x, heights.y, 0.5 + 0.5*side);
        float dp = 0.005*(heights.y-heights.x)*width*width/(radius*radius*radius);
        float rise = width + 0.16*runM;
        float a = saturate((aft+width)/rise);
        float b = saturate((runM-aft)/(0.84*runM));
        float start = a*a*(3-2*a), endK = b*b*(3-2*b);
        float env = start * endK;
        float de = 6*a*(1-a)*endK/rise - start*6*b*(1-b)/(0.84*runM);

        // A narrow crest and broad return trough with zero net section
        // integral on an unbounded flank. Differentiate the same profile
        // analytically for shading even when the mesh undersamples the crest.
        float q = (radius-ridge)/width;
        float g = exp(-q*q);
        float broad = exp(-0.25*q*q);
        float profile = 2*g-broad;
        float dq = q*(0.5*broad-4*g)/width;
        float alongSlope = peak*(de*profile-env*dq*dr);
        float crossSlope = env*(peak*dq*side+dp*profile);
        float breaking = smoothstep(0.12, 0.52, peak/width);
        result += float4(peak*env*profile, rightDir*crossSlope-pose.zw*alongSlope,
                         1.1*breaking*env*g*g*lace);
    }
    return result;
}

void FL_BowShade(float2 p, float footprintM, inout float2 gradient, inout float4 field)
{
    float4 wave = FL_Bow(p);
    float fade = 1.0 - smoothstep(0.06, 0.35, footprintM);
    gradient += wave.yz * fade;
    field.ba += wave.w * fade * float2(0.78, 0.18);
}
