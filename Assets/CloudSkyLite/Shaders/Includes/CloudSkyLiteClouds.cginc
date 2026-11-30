#ifndef CLOUDSKY25D_CLOUDS_INCLUDED
#define CLOUDSKY25D_CLOUDS_INCLUDED

// ============================================================================
// CloudSky 2.5D - Scheme A: Natural Ground-View 2.5D Cumulus + 1-Layer 2D High Clouds
//   - Zero 3D textures at runtime: 100% 2D textures (~7.4 MB disk / ~6 MB VRAM)
//   - _Cloud25DDetailTex stores a 2D-packed 8x8 padded flipbook of a TRUE 96x96x64
//     seamless 3D Worley+Curl volume -> genuine 3D spherical cauliflower billows,
//     sharp Mip 0 connected cloud streets, and ZERO 2D extrusion cones or pancake bands!
//   - Main clouds: adaptive curved-shell steps + 3-step exact surface bisection
//     + 2-tap profile-accurate 2D sun shadow + Hillaire 3-octave scattering
//   - High clouds: single spherical-shell 2D projection + 1-tap sun shadow
// ============================================================================

#define CS25D_EARTH_RADIUS_M 6360000.0

CS25D_TEX2D(_Cloud25DFormTex);    // R: formationA [0..0.844], G: V11 topHeight [0.76..1], B: basePull, A: formationB
CS25D_TEX2D(_Cloud25DDetailTex);  // 8x8 padded 2D flipbook of true 3D Worley+Curl volume (R: sharp, G: med, B: warp, A: wisps)
CS25D_TEX2D(_Cloud25DProfileTex); // Exact V11 5-tier profile LUT (R: taper+heightMult, G: extinction, B: erosionNoise)
CS25D_TEX2D(_HighCloud2DTex);     // R: Cirrus uncinus, G: Altocumulus rafts, B: Altostratus, A: macro mask
#if defined(_CLOUDSKY25D_CLOUD_PAINT)
CS25D_TEX2D(_Cloud25DPaintTex);   // 256x256 RGB local paint mask (R: clear hole, G: cumulus, B: dense storm/overcast)
float _UseCloudPaint;
float _CloudPaintProjection;      // 0 = Sky-Dome Horizon Mapping (covers full 360 horizon), 1 = World Planar XZ
float4 _CloudPaintParams;         // xy: world center XZ (m), z: world span diameter (m), w: paint opacity [0..1]
float _CloudPaintFeather;         // Organic cloud-street edge breakup so brush strokes never look like round circles
float _CloudPaintFollowWind;
#endif

float _CloudBase;
float _CloudThickness;
float _CloudCoverage;         // 0..10 unified slider (0 = strict clear sky, 3.8 = cumulus, 8.8 = overcast)
float _CloudScale;            // Macro cloud field tile meters (default 12000m)
float _DetailScale;           // 3D cauliflower cell scale meters (default 1180m)
float _DetailStrength;        // Cauliflower carving strength (default 1.15)
float _DetailVerticalShift;   // Vertical detail aspect control (default 0.65 -> 1180x800x1180m)
float _CloudExtinction;       // Optical extinction multiplier (default 1.80)
float _CloudSteps;            // Default 18 (8..32)
float _MaxCloudDistance;      // Default 50000m
float _MirrorQuality;         // 0..1 (0 hides clouds in VRChat mirrors)

float _SoftRimWidth;
float _BackdropTranslucency;
float _SkyBlueShadowTint;
float _BillowPlumpness;
float _HeightShear;
float _ErosionPower;
float _EvolutionSpeed;

float _ForwardScattering;
float _BackwardScattering;
float _MultipleScattering;
float _PhiFwdIntensity;
float _AmbientIntensity;
float _SunCloudIntensity;
float _MoonCloudIntensity;
float _StarCloudIntensity;
float _AerialPerspective;
float4 _CloudTint;

float4 _Wind;            // xy: direction, z: speed (m/s), w: detail morph speed
float _CloudTime;        // < 0 uses _Time.y
float4 _CloudSeedOffset; // xz world layout offset

float _HighCloudCoverage;
float _HighCloudAltitude;
float _HighCloudOpacity;
float _HighCloudScale;
float _HighCloudStyle;   // 0 = Cirrus, 1 = Altocumulus, 2 = Blended
float _HighCloudRotation;
float _HighCloudWindSpeed;
float _HighCloudLightResponse;
float _HighCloudHorizonFade;
float4 _HighCloudTint;

#ifndef CS25D_VRCHAT_GLOBALS_DECLARED
#define CS25D_VRCHAT_GLOBALS_DECLARED
float _VRChatMirrorMode;
float _VRChatCameraMode;
#endif

struct CS25DCloudResult
{
    float3 radiance;
    float transmittance;
    float transportTransmittance;
    float meanDistance;
    float iterations;
};

float CS25DCloudTime()
{
    return (_CloudTime < 0.0) ? _Time.y : _CloudTime;
}

float2 CS25DWindDirXZ()
{
    float lenSq = dot(_Wind.xy, _Wind.xy);
    return (lenSq > 1e-5) ? (_Wind.xy * rsqrt(lenSq)) : float2(0.8, 0.6);
}

float2 CS25DCloudWind(float time)
{
    return CS25DWindDirXZ() * _Wind.z * time;
}

float CS25DCloudAltitude(float3 posWS)
{
    float rp = CS25D_EARTH_RADIUS_M;
    float num = posWS.y * (posWS.y + 2.0 * rp) + posWS.x * posWS.x + posWS.z * posWS.z;
    return num / (sqrt(max(rp * rp + num, 1.0)) + rp);
}

float2 CS25DSphereIntersect(float3 origin, float3 direction, float radius)
{
    float rDist = length(origin);
    float b = dot(origin, direction);
    float c = (rDist - radius) * (rDist + radius);
    float disc = b * b - c;
    if (disc < 0.0)
        return float2(-1.0, -1.0);
    float root = sqrt(max(disc, 0.0));
    float q = -b - ((b >= 0.0) ? root : -root);
    float t0 = q;
    float t1 = (abs(q) > 1e-5) ? (c / q) : -b;
    return float2(min(t0, t1), max(t0, t1));
}

bool CS25DCloudLayerRange(float3 originWS, float3 direction, float bottomAlt, float topAlt,
    float maxDistance, out float startDist, out float endDist)
{
    startDist = 0.0;
    endDist = 0.0;
    float3 originPS = originWS + float3(0.0, CS25D_EARTH_RADIUS_M, 0.0);
    float2 outer = CS25DSphereIntersect(originPS, direction, CS25D_EARTH_RADIUS_M + topAlt);
    startDist = max(outer.x, 0.0);
    endDist = outer.y;
    if (endDist <= startDist)
        return false;

    float2 inner = CS25DSphereIntersect(originPS, direction, CS25D_EARTH_RADIUS_M + bottomAlt);
    if (inner.y > 0.0)
    {
        if (inner.x > startDist)
            endDist = min(endDist, inner.x);
        else
            startDist = max(startDist, inner.y);
    }

    float groundFloor = min(-10.0, originWS.y - 8.0);
    float2 ground = CS25DSphereIntersect(originPS, direction, max(CS25D_EARTH_RADIUS_M + groundFloor, 1000.0));
    if (ground.x > 0.0)
        endDist = min(endDist, ground.x);

    endDist = min(endDist, startDist + maxDistance);
    return endDist > startDist + 1.0;
}

float CS25DCloudPhase(float cosine, float g)
{
    g = clamp(g, -0.92, 0.92);
    return (1.0 - g * g) / (4.0 * CS25D_PI * pow(max(1.0 + g * g - 2.0 * g * cosine, 0.001), 1.5));
}

float3 CS25DCompressDirectShoulder(float3 directLum, float3 lightCol)
{
    float lightLuma = dot(lightCol, float3(0.2126, 0.7152, 0.0722));
    if (lightLuma <= 1e-5)
        return directLum;
    float dirScale = dot(directLum, float3(0.2126, 0.7152, 0.0722)) / lightLuma;
    float compressed = dirScale / (1.0 + max(dirScale - 0.55, 0.0) * 0.65);
    return directLum * ((dirScale > 1e-5) ? (compressed / dirScale) : 1.0);
}

// Exact V11 0..10 coverage-to-density curve (matches CloudSkyUdsClouds.GetEffectiveInternalDensity)
void CS25DDecodeCoverageCurve(float cov0to10, out float internalDensity, out float macroVar, out float overcastLerp)
{
    float cov03 = clamp(cov0to10, 0.0, 10.0) * 0.3;
    float zeroPush = (cov03 < 0.2) ? (0.2 * (1.0 - cov03 / 0.2)) : 0.0;
    internalDensity = clamp((cov03 - zeroPush) * 1.15, -0.20, 3.00);
    macroVar = 0.16 * saturate(cov03 / 0.30) * (1.0 - saturate((cov03 - 1.75) / 0.20));
    overcastLerp = saturate((cov03 - 1.98) / 0.24);
}

// Evaluate 2D macro cloud envelope at sharp Mip 0..3 (preserves connected cloud streets, wisps & natural bridges!)
// Loop-invariant windDir, windDrift, evoBlend & scaleM are hoisted to avoid 8x redundant trig/rsqrt per step!
// Returns float4(cov2D, hLocal, finalDensityPos, normalizedHill)
float4 CS25DSampleMacro2D(float3 worldPos, float alt, float2 windDir, float2 windDrift, float evoBlend, float scaleM,
    float internalDensity, float macroVar, float overcastLerp, float mip, out float rawFormR)
{
    rawFormR = 0.0;
    float normAlt = (alt - _CloudBase) / max(_CloudThickness, 50.0);
    if (normAlt <= 0.0 || normAlt >= 1.0)
        return float4(0.0, 0.0, 0.0, 0.0);

    float shearMeters = normAlt * normAlt * min(_CloudThickness, 1600.0) * saturate(_HeightShear) * (1.0 - overcastLerp);
    float2 uv = (worldPos.xz - windDir * shearMeters + windDrift + _CloudSeedOffset.xz) / scaleM;

    float4 formSample = CS25D_SAMPLE_REPEAT(_Cloud25DFormTex, uv, mip);

    // Smooth in-place cloud evolution by cross-blending R and A channels
    float formR = lerp(formSample.r, formSample.a, evoBlend);
    rawFormR = formR;

    // Non-orthogonal golden-ratio macro clearing corridors (MacroScale = 1.30 -> inv = 0.76923)
    float2 pA = frac(uv * 0.76923) * (2.0 * CS25D_PI);
    float2 rotUV = float2(uv.x * 0.819152 - uv.y * 0.573576, uv.x * 0.573576 + uv.y * 0.819152);
    float2 pB = frac(rotUV * 0.47541) * (2.0 * CS25D_PI);
    float macroWave = sin(pA.x) * sin(pA.y) * 0.55 + sin(pB.x + 1.3) * cos(pB.y - 0.7) * 0.45;
    float macroGate = saturate((internalDensity + 0.02) / 0.34) * (1.0 - saturate((internalDensity - 2.01) / 0.24));

    float finalDensity = clamp(internalDensity + macroWave * macroVar * macroGate * (1.0 - overcastLerp), -0.20, 3.00);
#if defined(_CLOUDSKY25D_CLOUD_PAINT)
    if (_UseCloudPaint > 0.5 && _CloudPaintParams.w > 0.001)
    {
        float2 paintXZ = worldPos.xz + ((_CloudPaintFollowWind > 0.5) ? windDrift : float2(0.0, 0.0));
        float2 relXZ = paintXZ - _CloudPaintParams.xy;
        float spanM = max(_CloudPaintParams.z, 2000.0);
        float2 paintUV;
        if (_CloudPaintProjection < 0.5)
        {
            // Sky-Dome Horizon Mapping: smoothly compresses radial distance from zenith (0m) out to maxR (spanM*0.5)
            // so overhead, mid-sky, and distant 50km horizon clouds all receive balanced paint resolution!
            float maxR = spanM * 0.5;
            float knee = maxR * 0.115;
            float r = length(relXZ);
            paintUV = relXZ * (0.5 * (maxR + knee) / (maxR * (r + knee))) + 0.5;
        }
        else
        {
            paintUV = relXZ / spanM + 0.5;
        }
        float2 edgeDist = 0.5 - abs(paintUV - 0.5);
        float borderFade = saturate(min(edgeDist.x, edgeDist.y) * 24.0) * saturate(_CloudPaintParams.w);
        if (borderFade > 0.001)
        {
            // Organic wind-curl domain warp + natural cloud-street skirt breakup:
            // turns smooth hand-drawn brush strokes into irregular, wind-sculpted cumulus clusters & wisp islands!
            float feather = saturate(_CloudPaintFeather);
            float2 organicWarp = (float2(formSample.g - 0.88, formSample.b - 0.48) * 0.045
                               + float2(sin(pB.x), cos(pA.y)) * 0.014) * feather;
            float2 sampleUV = clamp(paintUV + organicWarp, 0.001, 0.999);
            float3 rawMask = saturate(CS25D_SAMPLE_CLAMP(_Cloud25DPaintTex, sampleUV, 0.0).rgb) * borderFade;

            float fieldBreakup = (formR - 0.40) * 0.82 * feather;
            float maskR = smoothstep(0.06, 0.94, rawMask.r + fieldBreakup * rawMask.r * (1.0 - rawMask.r) * 2.2);
            float maskG = smoothstep(0.06, 0.94, rawMask.g + fieldBreakup * rawMask.g * (1.0 - rawMask.g) * 2.6);
            float maskB = smoothstep(0.06, 0.94, rawMask.b + fieldBreakup * rawMask.b * (1.0 - rawMask.b) * 2.2);

            float naturalCumulusDensity = 1.46 + macroWave * 0.22;
            float naturalBankDensity = 2.80 + macroWave * 0.12;
            finalDensity = lerp(finalDensity, -0.20, maskR);               // R: Clear-sky hole
            finalDensity = lerp(finalDensity, naturalCumulusDensity, maskG); // G: Organic cumulus cluster
            finalDensity = lerp(finalDensity, naturalBankDensity, maskB);    // B: Dense cloud bank
        }
    }
#endif
    float fdPos = max(finalDensity, 0.0);

    // UDS cubic coverage threshold with strict [-0.20] zero-push clear-sky guarantee
    float oneMinusD = max(1.0 - finalDensity / 6.5, 0.0);
    float threshold = oneMinusD * oneMinusD * oneMinusD - 0.25;
    float cov2D = formR - threshold;
    if (cov2D <= 0.0)
        return float4(0.0, normAlt, fdPos, 0.0);

    // Exact V11 cloud-base undulation & per-cloud towering skyline variation
    float floorVar = lerp(0.10, 0.80, saturate(finalDensity - 1.5));
    float pullK = (formSample.b * formSample.b) * floorVar;
    float hDeformed = normAlt + pullK * (normAlt - 1.0);
    if (hDeformed <= 0.0005)
        return float4(0.0, 0.0, fdPos, 0.0);

    float gHeight = saturate((formSample.g - 0.76) * 4.1667);
    float macroLift = saturate(macroWave * 0.5 + 0.5);
    float rawTopScale = lerp(0.54, 1.00, saturate(gHeight * 0.74 + macroLift * 0.26));
    float topScale = lerp(1.0, rawTopScale, 0.62 * (1.0 - overcastLerp));
    float hLocal = saturate(hDeformed) / max(topScale, 0.24);
    if (hLocal >= 1.0)
        return float4(0.0, 1.0, fdPos, 0.0);

    float normalizedHill = saturate(cov2D / max(1.0 - threshold, 1e-4));
    // Convex cumulus shoulder rounding: turns pointed Perlin tents (^) into plump rounded cumulus pillows!
    float convexHill = sqrt(normalizedHill) * 0.86;
    normalizedHill = lerp(normalizedHill, convexHill, 0.48 * (1.0 - overcastLerp));
    return float4(cov2D, hLocal, fdPos, normalizedHill);
}

// Seamless trilinear lookup into the 2D-packed 8x8 Z-slice 3D Worley+Curl volume (ZERO Texture3D, ZERO tile seams!)
float4 CS25DSampleVolume3DAtlas(float3 uvw, float mip)
{
    float2 xy = frac(uvw.xy);
    float zCoord = frac(uvw.z) * 64.0 - 0.5;
    int zi0 = (int)floor(zCoord);
    uint z0 = (uint)(zi0 + 64) & 63u;
    uint z1 = (z0 + 1u) & 63u;
    float fz = zCoord - floor(zCoord);

    // 8x8 tile grid: tile = 1/8 (0.125), periodic wrap border = 1/64 (0.015625), inner slice = 6/64 (0.09375)
    float2 baseXY = 0.015625 + xy * 0.09375;
    float2 uv0 = float2((float)(z0 & 7u), (float)(z0 >> 3u)) * 0.125 + baseXY;
    float2 uv1 = float2((float)(z1 & 7u), (float)(z1 >> 3u)) * 0.125 + baseXY;
    float safeMip = clamp(mip, 0.0, 2.4);

    float4 s0 = CS25D_SAMPLE_REPEAT(_Cloud25DDetailTex, uv0, safeMip);
    float4 s1 = CS25D_SAMPLE_REPEAT(_Cloud25DDetailTex, uv1, safeMip);
    return lerp(s0, s1, fz);
}

// Profile-accurate 1-tap optical density probe along sun/moon direction for 2.5D self-shadowing
float CS25DSampleSunShadowTap(float3 samplePos, float2 windDir, float2 windDrift, float evoBlend, float scaleM,
    float internalDensity, float macroVar, float overcastLerp, float mip)
{
    float alt = CS25DCloudAltitude(samplePos);
    float rawR;
    float4 macro = CS25DSampleMacro2D(samplePos, alt, windDir, windDrift, evoBlend, scaleM, internalDensity, macroVar, overcastLerp, mip, rawR);
    if (macro.x <= 0.0001)
        return 0.0;

    float hLocal = macro.y;
    float3 prof = CS25D_SAMPLE_CLAMP(_Cloud25DProfileTex, float2(saturate(macro.z / 3.0), hLocal), 0.0).rgb;
    float dimProf = saturate(macro.w - (1.0 - prof.r));
    if (dimProf <= 0.001)
        return 0.0;

    float meanErode = 0.18 * saturate(_DetailStrength * 0.65) * prof.b * (1.0 - overcastLerp);
    float shape = max(dimProf - meanErode, 0.0);
    float botRamp = smoothstep(0.0, 0.09, hLocal);
    float profileExt = pow(max(prof.g, 0.0), 1.95) * botRamp;
    return shape * profileExt * max(_CloudExtinction, 0.05) * 0.115;
}

// Dual-hemisphere zenith/horizon sky ambient (natural day sky-blue shadows, warm sunset bellies, deep indigo night)
float3 CS25DEvaluateSkyGroundAmbient(float3 viewDir, float3 lightDir, float3 lightCol,
    float3 ambientTop, float3 ambientSunHorizon, float3 ambientBottom,
    float extinctionSum, float hLocal, float localSigma, bool isNightMoon, float solarElevY)
{
    float upwardAO = exp(-extinctionSum * max(lightDir.y, 0.06) * 0.18);
    float daySkyAO = lerp(0.72, 1.0, smoothstep(0.0, 0.68, hLocal)) * lerp(0.72, 1.0, upwardAO);

    float twilight = 1.0 - smoothstep(-0.015, 0.22, solarElevY);
    float blueHourBell = (1.0 - smoothstep(-0.038, -0.005, solarElevY)) * smoothstep(-0.150, -0.080, solarElevY);
    float coreSelfOcc = lerp(0.58, 1.0, exp(-localSigma * 36.0));
    float twilightZenithVis = lerp(lerp(0.46, 0.68, blueHourBell), 1.12, smoothstep(0.04, 0.80, hLocal))
        * lerp(0.74, 1.0, exp(-extinctionSum * 0.07)) * coreSelfOcc;
    float skyAO = lerp(daySkyAO, twilightZenithVis, twilight);

    float3 neutralTop = dot(ambientTop, float3(0.2126, 0.7152, 0.0722)).xxx;
    float blueShadow = saturate(_SkyBlueShadowTint);
    float minDesat = lerp(0.26, 0.06, blueShadow);
    float maxDesat = lerp(0.74, 0.14, blueShadow);
    float baseDesat = lerp(maxDesat, minDesat, upwardAO * smoothstep(0.0, 0.65, hLocal));
    float3 cloudTopAmb = lerp(ambientTop, neutralTop, baseDesat * (1.0 - twilight))
                       * lerp(1.0, 1.18, blueShadow * (1.0 - twilight));

    float2 vXZ = viewDir.xz;
    float2 lXZ = lightDir.xz;
    float vLen = length(vXZ);
    float lLen = length(lXZ);
    float horizCos = (vLen > 1e-4 && lLen > 1e-4) ? dot(vXZ / vLen, lXZ / lLen) : 0.0;
    float sunSideWeight = smoothstep(-0.35, 0.82, horizCos);
    float clarityCoolMode = saturate((_TwilightBlueClarity - 0.45) / 0.55);
    float depressionGate = isNightMoon ? 0.20 : smoothstep(-0.055, -0.008, solarElevY);
    float warmHorizSolid = isNightMoon
        ? 0.18
        : (lerp(1.0 - clarityCoolMode * 0.92, 1.0, smoothstep(-0.042, -0.006, solarElevY)) * depressionGate);
    float3 dirHorizon = lerp(ambientBottom, ambientSunHorizon, lerp(0.32, 1.0, twilight) * sunSideWeight * warmHorizSolid);

    float3 groundAlbedo = isNightMoon
        ? saturate(_GroundColor.rgb) * 0.45
        : lerp(saturate(_GroundColor.rgb), lerp(float3(0.28, 0.30, 0.32), saturate(_GroundColor.rgb), 0.50), 1.0 - twilight);
    float3 groundBounce = (lightCol * (saturate(lightDir.y) * 0.16) + lerp(neutralTop, ambientTop, twilight) * 0.68) * groundAlbedo;
    float topLuma = max(dot(cloudTopAmb, float3(0.2126, 0.7152, 0.0722)), 1e-6);
    float botLuma = max(dot(dirHorizon, float3(0.2126, 0.7152, 0.0722)), 1e-6);
    float dayClamp = smoothstep(0.06, 0.32, solarElevY);
    float maxHorizRatio = lerp(0.58, 1.75, warmHorizSolid);
    float duskCap = min(1.0, (topLuma * maxHorizRatio) / botLuma);
    float capScale = lerp(duskCap, min(1.0, (topLuma * 0.76) / botLuma), dayClamp);
    float3 cloudBotAmb = lerp(groundBounce, dirHorizon * capScale, lerp(lerp(0.28, 0.80, warmHorizSolid), 0.34, dayClamp));

    // In Blue Hour, keep cloud crowns & bellies in velvety deep slate-sapphire (darker than glowing cobalt sky dome!)
    cloudTopAmb *= lerp(1.0, 0.88, blueHourBell);
    float3 sapphireBelly = cloudTopAmb * float3(0.28, 0.38, 0.58);
    cloudBotAmb = lerp(cloudBotAmb, sapphireBelly, blueHourBell * lerp(0.45, 0.78, clarityCoolMode));

    float wispSkyLift = twilight * exp(-localSigma * 65.0) * 0.18;
    float dayDownAO = lerp(0.34, 0.62, 1.0 - smoothstep(0.0, 0.68, hLocal));
    float twilightDownAO = lerp(0.92, 0.10, smoothstep(0.02, 0.52, hLocal)) * coreSelfOcc;
    float downAO = lerp(dayDownAO, twilightDownAO, twilight);

    return _AmbientIntensity * (cloudTopAmb * (0.90 * skyAO + wispSkyLift) + cloudBotAmb * (0.40 * downAO));
}

// ============================================================================
// Main 2.5D Cloud Raymarcher (True 3D Flipbook Carving + Sharp V11 Macro Field)
// ============================================================================
CS25DCloudResult CS25DTraceMainClouds(float3 originWS, float3 direction,
    float3 sunDir, float3 sunColor, float3 ambTop, float3 ambSunHoriz, float3 ambBot,
    float rayFootprint, float jitter,
    float3 moonDir, float3 moonColor, float3 moonAmbTop, float3 moonAmbSunHoriz, float3 moonAmbBot)
{
    CS25DCloudResult result;
    result.radiance = 0.0;
    result.transmittance = 1.0;
    result.transportTransmittance = 1.0;
    result.meanDistance = 0.0;
    result.iterations = 0.0;

    bool hasPaintOverride = false;
#if defined(_CLOUDSKY25D_CLOUD_PAINT)
    hasPaintOverride = (_UseCloudPaint > 0.5 && _CloudPaintParams.w > 0.001);
#endif
    if ((!hasPaintOverride && _CloudCoverage <= 0.005) || _CloudExtinction <= 0.0001)
        return result;

    float quality = (_VRChatMirrorMode > 0.5)
        ? saturate(_MirrorQuality)
        : ((_VRChatCameraMode > 1.5) ? 0.85 : 1.0);
    if (quality <= 0.01)
        return result;

    float botAlt = max(_CloudBase, 150.0);
    float thick = max(_CloudThickness, 200.0);
    float maxDist = clamp(_MaxCloudDistance, 15000.0, 90000.0)
                  * ((_VRChatMirrorMode > 0.5) ? lerp(0.45, 0.85, quality) : 1.0);

    float startDist, endDist;
    if (!CS25DCloudLayerRange(originWS, direction, botAlt, botAlt + thick, maxDist, startDist, endDist))
        return result;

    float time = CS25DCloudTime();
    float internalDensity, macroVar, overcastLerp;
    CS25DDecodeCoverageCurve(_CloudCoverage, internalDensity, macroVar, overcastLerp);

    // Dominant celestial light selection (smooth sun <-> moon twilight crossover)
    float3 sCol = sunColor * max(_SunCloudIntensity, 0.0);
    float3 sAmbTop = ambTop * max(_SunCloudIntensity, 0.0);
    float3 sAmbHoriz = ambSunHoriz * max(_SunCloudIntensity, 0.0);
    float3 sAmbBot = ambBot * max(_SunCloudIntensity, 0.0);

    float3 mCol = moonColor * max(_MoonCloudIntensity, 0.0);
    float3 mAmbTop = moonAmbTop * max(_MoonCloudIntensity, 0.0);
    float3 mAmbHoriz = moonAmbSunHoriz * max(_MoonCloudIntensity, 0.0);
    float3 mAmbBot = moonAmbBot * max(_MoonCloudIntensity, 0.0);

    float midCloudKm = max((_AtmosphereAltitude + botAlt + thick * 0.5) * 0.001, 0.003);
    float3 effSunAtCloud = sCol * CS25DSunTransmittance(midCloudKm, sunDir.y);
    float sunLuma = dot(effSunAtCloud, float3(0.2126, 0.7152, 0.0722));
    float moonLuma = dot(mCol, float3(0.2126, 0.7152, 0.0722));
    float moonRatio = any(mCol > 0.0) ? (moonLuma / max(sunLuma + moonLuma, 1e-6)) : 0.0;
    bool useMoon = (moonRatio >= 0.5);
    float dirDominance = any(mCol > 0.0) ? smoothstep(0.0, 0.36, abs(moonRatio - 0.5) * 2.0) : 1.0;

    float3 activeLightDir = useMoon ? moonDir : sunDir;
    float3 activeLightBase = (useMoon ? mCol : sCol) * dirDominance;
    // Grazing-twilight crimson/rose shift applies strictly to solar sunset, NEVER to lunar night!
    float sunsetBand = smoothstep(-0.048, 0.002, activeLightDir.y) * (1.0 - smoothstep(0.004, 0.085, activeLightDir.y));
    float3 sunsetDye = useMoon ? float3(1.0, 1.0, 1.0) : lerp(float3(1.0, 1.0, 1.0), float3(1.32, 0.62, 0.54), sunsetBand * 0.82);
    // For moon, use gentle cool elevation fade instead of orange solar ozone extinction!
    float3 lightTrans = useMoon
        ? (float3(0.86, 0.93, 1.00) * smoothstep(-0.03, 0.16, moonDir.y))
        : CS25DSunTransmittance(midCloudKm, activeLightDir.y);
    float3 activeLightAtCloud = activeLightBase * lightTrans * sunsetDye;
    float3 crossFill = (effSunAtCloud + mCol * 0.35) * ((1.0 - dirDominance) * 0.06);
    float3 activeAmbTop = sAmbTop + mAmbTop + crossFill;
    float3 activeAmbHoriz = sAmbHoriz + mAmbHoriz + crossFill;
    float3 activeAmbBot = sAmbBot + mAmbBot + crossFill * 0.5;

    // Precompute 3-octave dual-lobe HG phase once per pixel
    float cosLight = dot(direction, activeLightDir);
    float phase0 = 0.85 * CS25DCloudPhase(cosLight, _ForwardScattering)
                 + 0.15 * CS25DCloudPhase(cosLight, -_BackwardScattering);
    float phase1 = 0.85 * CS25DCloudPhase(cosLight, _ForwardScattering * 0.5)
                 + 0.15 * CS25DCloudPhase(cosLight, -_BackwardScattering * 0.5);
    float phase2 = 0.85 * CS25DCloudPhase(cosLight, _ForwardScattering * 0.25)
                 + 0.15 * CS25DCloudPhase(cosLight, -_BackwardScattering * 0.25);

    float fwdPeakShare = lerp(0.30, 0.52, saturate(_SoftRimWidth * 0.70 + (1.0 - smoothstep(-0.02, 0.16, sunDir.y)) * 0.30));
    float transportShare = 1.0 - 0.999 * fwdPeakShare;

    // ------------------------------------------------------------------------
    // Coarse-to-Fine March with 3-Step Exact Curved-Envelope Bisection
    // ------------------------------------------------------------------------
    int fineBudget = (int)clamp(round(_CloudSteps * quality), 8.0, 32.0);
    int maxTotalIter = clamp(fineBudget * 3 + 28, 44, 116);
    float extent = endDist - startDist;

    float2 windDir = CS25DWindDirXZ();
    float2 windDrift = windDir * (_Wind.z * time);
    float evoBlend = (0.5 - 0.5 * cos(time * max(_EvolutionSpeed, 0.0) * 0.018)) * 0.42;
    float detScaleM = max(_DetailScale, 250.0);
    float vertAspect = clamp(0.35 + _DetailVerticalShift, 0.30, 1.80);
    float3 scale3D = float3(detScaleM, max(detScaleM * (0.68 / vertAspect), 220.0), detScaleM);
    float formScaleM = max(_CloudScale, 1500.0);
    float detailStrength = max(_DetailStrength, 0.0);
    float erodePow = clamp(_ErosionPower, 1.0, 4.0);
    float plumpness = saturate(_BillowPlumpness) * (1.0 - overcastLerp);
    float softRim = saturate(_SoftRimWidth);
    float phiGain = max(_PhiFwdIntensity, 0.0);
    float sunElevLift = useMoon ? 0.36 : saturate(0.35 + 0.65 * saturate(activeLightDir.y * 4.5 + 0.30));

    float3 shadowDir = normalize(float3(activeLightDir.x, max(activeLightDir.y, 0.14), activeLightDir.z));
    float shadowTap1 = lerp(220.0, 340.0, overcastLerp);
    float shadowTap2 = lerp(860.0, 1380.0, overcastLerp);
    bool hasDirectFlux = dot(activeLightAtCloud, float3(1.0, 1.0, 1.0)) > 1e-5;

    float baseFineStep = clamp(thick / max((float)fineBudget * 1.40, 8.0), 32.0, 76.0);
    float baseCoarseStep = clamp(extent / max((float)fineBudget * 2.4, 24.0), 90.0, 520.0);

    // Deterministic coarse start avoids pixel-to-pixel checkerboard skip on thin overhead cloud fringes
    float t = startDist + 0.25 * min(baseCoarseStep * 0.35, extent * 0.04);
    float prevAdvance = baseCoarseStep * 0.5;
    bool inFineMode = false;
    int emptyFineCount = 0;
    int fineStepsTaken = 0;
    float weightSum = 0.0;

    [loop]
    for (int iter = 0; iter < 116; ++iter)
    {
        if (iter >= maxTotalIter || t >= endDist || result.transmittance <= 0.010)
            break;

        result.iterations += 1.0;

        float distScale = 1.0 + smoothstep(4200.0, 34000.0, t) * 1.20;
        float fineStep = clamp(baseFineStep * distScale, 30.0, 120.0);
        float coarseStep = clamp(max(baseCoarseStep * (0.65 + 0.45 * distScale), fineStep * 2.2), 88.0, 540.0);

        float3 posWS = originWS + direction * t;
        float alt = CS25DCloudAltitude(posWS);
        float footM = max(t * rayFootprint, 1.5);
        // Sharp Mip 0 for near/mid clouds preserves connected V11 cloud streets; gently filter far horizon > 14 km
        float formMip = clamp(log2(max(max(footM, fineStep * 0.35) * (1024.0 / formScaleM), 1.0)) * 0.65, 0.0, 3.0);

        float rawFormR;
        float4 macro = CS25DSampleMacro2D(posWS, alt, windDir, windDrift, evoBlend, formScaleM, internalDensity, macroVar, overcastLerp, formMip, rawFormR);
        float3 profileRGB = 0.0;
        float dimProf = 0.0;
        if (macro.x > 0.0001)
        {
            profileRGB = CS25D_SAMPLE_CLAMP(_Cloud25DProfileTex, float2(saturate(macro.z / 3.0), macro.y), 0.0).rgb;
            dimProf = saturate(macro.w - (1.0 - profileRGB.r));
        }
        bool hasCloudDome = (dimProf > 0.0005);

        if (!inFineMode)
        {
            if (hasCloudDome)
            {
                // 5-step exact curved-dome bisection locks onto cloud surface within < 16m even on far horizon!
                // Kept as [loop] instead of [unroll] to cut ~1,200 instruction slots & keep VGPR register pressure low!
                float tLo = max(startDist, t - prevAdvance);
                float tHi = t;
                [loop]
                for (int b = 0; b < 5; ++b)
                {
                    float tMid = 0.5 * (tLo + tHi);
                    float3 pMid = originWS + direction * tMid;
                    float altMid = CS25DCloudAltitude(pMid);
                    float rTmp;
                    float4 mMid = CS25DSampleMacro2D(pMid, altMid, windDir, windDrift, evoBlend, formScaleM, internalDensity, macroVar, overcastLerp, formMip, rTmp);
                    bool midHit = false;
                    if (mMid.x > 0.0001)
                    {
                        float pR = CS25D_SAMPLE_CLAMP(_Cloud25DProfileTex, float2(saturate(mMid.z / 3.0), mMid.y), 0.0).r;
                        midHit = (mMid.w - (1.0 - pR)) > 0.0005;
                    }
                    if (midHit) tHi = tMid;
                    else tLo = tMid;
                }
                inFineMode = true;
                emptyFineCount = 0;
                // Full [0..1] unit-step quadrature phase starting from exact surface tHi eliminates 100% of Venetian-blind bands!
                t = min(endDist, tHi + jitter * fineStep);
                prevAdvance = fineStep;
                continue;
            }
            prevAdvance = coarseStep;
            t += coarseStep;
            continue;
        }

        if (!hasCloudDome)
        {
            emptyFineCount++;
            if (emptyFineCount >= 3)
                inFineMode = false;
            prevAdvance = fineStep;
            t += fineStep;
            continue;
        }

        emptyFineCount = 0;
        float hLocal = macro.y;
        float nonOvercast = 1.0 - overcastLerp;
        float nearGate = 1.0 - smoothstep(2400.0, 11000.0, t);

        // V11 TopCohesion: keeps upper cloud crowns cohesive & connected while evaporating detached crumbs
        float topCoh = 0.68 * nonOvercast;
        float crestCohesion = topCoh * smoothstep(0.26, 0.52, hLocal);
        float outlierClean = crestCohesion * (1.0 - smoothstep(0.04, 0.25, dimProf));
        float neckBridge = crestCohesion * smoothstep(0.18, 0.28, dimProf) * (1.0 - smoothstep(0.28, 0.42, dimProf));

        // True 3D Spherical Cauliflower Carving with Nyquist step-locked anti-aliasing (ZERO pixel stipple!)
        float finalShape = dimProf;
        if (detailStrength > 0.001 && nonOvercast > 0.001)
        {
            float normAlt = saturate((alt - botAlt) / thick);
            float2 shearXZ = windDir * (normAlt * normAlt * min(thick, 1600.0) * saturate(_HeightShear) * nonOvercast);
            float3 shiftPos = float3(
                posWS.x - shearXZ.x + windDrift.x + _CloudSeedOffset.x,
                (alt - botAlt) + time * max(_EvolutionSpeed, 0.0) * 6.0,
                posWS.z - shearXZ.y + windDrift.y + _CloudSeedOffset.z);

            float3 base3DPos = shiftPos / scale3D;
            // Exact Nyquist filter: highest Worley octave in mainDet is k=14 (cell size = detScaleM / 14 ~ 84m).
            // Preserves 100% Mip 0 crisp 3D cauliflower overhead while preventing sub-step stipple on far horizon!
            float nyquistM = max(footM * 2.2, fineStep * 1.25);
            float detMip = clamp(log2(max(nyquistM * (14.0 / detScaleM), 1.0)), 0.0, 2.2);
            float4 mainDet = CS25DSampleVolume3DAtlas(base3DPos, detMip);

            float erodeVal = lerp(mainDet.r, mainDet.g, 0.18);
            if (plumpness > 0.001)
                erodeVal = lerp(erodeVal, erodeVal * erodeVal * (3.0 - 2.0 * erodeVal) * 0.94, plumpness * 0.42);
            erodeVal = lerp(erodeVal, max(erodeVal, 0.58), outlierClean * 0.85);

            // Strong 3D spherical carving across flanks & sparse clouds (above flat h=0.05 base) for organic ragged cumulus!
            float sparseBoost = lerp(1.22, 1.0, smoothstep(0.4, 1.4, macro.z));
            float flankCarve = 0.72 * smoothstep(0.03, 0.14, hLocal);
            float distDetFade = 1.0 - smoothstep(18000.0, 44000.0, t) * 0.30;
            float erosionWeight = detailStrength * sparseBoost * distDetFade * max(profileRGB.b, flankCarve) * nonOvercast;
            finalShape = dimProf - pow(max(erodeVal, 0.0), erodePow) * (erosionWeight * (1.0 - 0.18 * neckBridge));

            // Band-limited 1.85x secondary 3D cauliflower + vapor wisps in near/mid field (nyquist-safe -> crisp & zero stipple!)
            float hfGate = (1.0 - smoothstep(3500.0, 14500.0, t)) * nonOvercast;
            if (hfGate > 0.015 && finalShape > -0.03 && dimProf < 0.76)
            {
                float hfMip = clamp(log2(max(nyquistM * (26.0 / detScaleM), 1.0)), 0.35, 2.3);
                float4 hfDet = CS25DSampleVolume3DAtlas(base3DPos * 1.85 + mainDet.rgb * 0.18, hfMip);
                float crev = saturate((hfDet.r - 0.36) * 2.65);
                float outerBand = (1.0 - smoothstep(0.38, 0.84, dimProf) * 0.60) * smoothstep(0.02, 0.10, hLocal);
                float crestCalm = 1.0 - 0.55 * crestCohesion * (1.0 - smoothstep(0.10, 0.32, dimProf));
                finalShape -= pow(crev, 2.0) * (detailStrength * 0.24 * hfGate * outerBand * crestCalm);

                float rimWisp = smoothstep(0.0, 0.12, dimProf) * (1.0 - smoothstep(0.12, 0.38, dimProf));
                finalShape -= (1.0 - hfDet.a) * (0.075 * detailStrength * rimWisp * hfGate);
            }
        }

        if (finalShape <= 0.0005)
        {
            prevAdvance = fineStep;
            t += fineStep;
            continue;
        }

        float stepLen = min(fineStep, max(endDist - t, 1.0));
        // Smooth outer cotton feathering + dense cumulus core (prevents 1-step hard alpha jumps on thin edges)
        float bottomRamp = smoothstep(0.0, 0.10, hLocal);
        float topRamp = 1.0 - smoothstep(lerp(0.92, 0.78, outlierClean), 1.0, hLocal);
        float effEdgeCrisp = 0.58 * (1.0 - 0.75 * outlierClean);
        float gExp = lerp(2.35, 1.72, effEdgeCrisp);
        float coreEntry = smoothstep(0.02, 0.16, finalShape);
        float baseLiftTarget = max(profileRGB.g, 0.30 * bottomRamp * topRamp * coreEntry);
        float effProfG = lerp(profileRGB.g, baseLiftTarget, nearGate * effEdgeCrisp * nonOvercast * 0.45);
        float profileExt = pow(max(effProfG, 0.0), gExp) * bottomRamp * topRamp;

        float coreLock = smoothstep(0.04, 0.22, finalShape);
        float rimFeather = (0.28 + softRim * 0.72) * nonOvercast * (1.0 - coreLock);
        float shaped = pow(max(finalShape, 0.0), lerp(1.05, 1.58, rimFeather));
        float farFade = 1.0 - smoothstep(maxDist * 0.42, maxDist * 0.96, t);
        float sigma = shaped * profileExt * max(_CloudExtinction, 0.05) * 0.38 * farFade;
        if (sigma <= 0.00001)
        {
            prevAdvance = fineStep;
            t += fineStep;
            continue;
        }

        fineStepsTaken++;
        float stepOD = sigma * stepLen;
        float alpha = 1.0 - exp(-stepOD);
        float weight = result.transmittance * alpha;
        result.transmittance *= (1.0 - alpha);
        result.transportTransmittance *= exp(-stepOD * transportShare);

        // 2-Tap Profile-Accurate 2D Directional Shadow
        float extinctionSum = 0.0;
        float cTop = 1.0;
        if (hasDirectFlux)
        {
            float3 pSun1 = posWS + shadowDir * shadowTap1;
            float3 pSun2 = posWS + shadowDir * shadowTap2;
            float s1 = CS25DSampleSunShadowTap(pSun1, windDir, windDrift, evoBlend, formScaleM, internalDensity, macroVar, overcastLerp, formMip + 0.35);
            float s2 = CS25DSampleSunShadowTap(pSun2, windDir, windDrift, evoBlend, formScaleM, internalDensity, macroVar, overcastLerp, formMip + 0.90);
            extinctionSum = sigma * min(stepLen * 0.45, 75.0)
                          + s1 * shadowTap1 * 0.95
                          + s2 * (shadowTap2 - shadowTap1) * 0.85;

            float sunwardDrop = saturate((sigma - s1) * 38.0 + 0.52);
            cTop = saturate(lerp(0.45, 1.05, sunwardDrop) * lerp(0.65, 1.10, smoothstep(0.10, 0.85, hLocal)));
        }

        // 1. Hillaire 3-octave dual-lobe directional scattering
        float ms = saturate(_MultipleScattering);
        float3 directLum = activeLightAtCloud * (
              exp(-extinctionSum)        * phase0
            + exp(-extinctionSum * 0.42) * phase1 * ms
            + exp(-extinctionSum * 0.176)* phase2 * (ms * ms));
        directLum = CS25DCompressDirectShoulder(directLum, activeLightAtCloud);

        // 2. Internal multiple-scattering glow (prevents dark muddy cumulus cores)
        float cBottom = 1.0 - exp(-max(hLocal, 0.01) / 0.22 * 1.20);
        float shadowFloor = lerp(0.28, 0.48, saturate(_SkyBlueShadowTint));
        float macroShadow = lerp(shadowFloor, 1.0, exp(-extinctionSum * 0.036));
        float msBuild = (1.0 - exp(-extinctionSum * 0.34)) * exp(-extinctionSum * 0.065);
        float wispGate = pow(saturate(1.0 - exp(-stepOD * 3.8)), 0.65);
        float phiRaw = cTop * cBottom * macroShadow * msBuild * phiGain * 1.85;
        float phiMapped = (1.0 - exp(-phiRaw * 0.62)) / 0.62;
        float3 phiLum = activeLightAtCloud * (phiMapped * 0.42 * sunElevLift * lerp(0.35, 1.0, wispGate));

        // 3. Zenith-cool + horizon-warm physical ambient
        float3 ambLum = CS25DEvaluateSkyGroundAmbient(direction, activeLightDir, activeLightAtCloud,
            activeAmbTop, activeAmbHoriz, activeAmbBot, extinctionSum, hLocal, sigma, useMoon, sunDir.y);

        float3 illumination = max((directLum + phiLum + ambLum) * _CloudTint.rgb, 0.0);
        result.radiance += weight * illumination;
        result.meanDistance += weight * t;
        weightSum += weight;

        float advance = fineStep * ((fineStepsTaken > fineBudget) ? 1.45 : 1.0);
        prevAdvance = advance;
        t += advance;
    }

    result.transmittance = saturate((result.transmittance - 0.010) / 0.990);
    result.transportTransmittance = max(result.transportTransmittance, result.transmittance);

    if (weightSum > 0.0001)
    {
        result.meanDistance /= weightSum;
        float horizonSmooth = smoothstep(0.006, lerp(0.056, 0.072, overcastLerp), direction.y);
        float cloudAlpha = (1.0 - result.transmittance) * horizonSmooth;
        float transportAlpha = (1.0 - result.transportTransmittance) * horizonSmooth;
        result.radiance *= horizonSmooth;
        result.transmittance = 1.0 - cloudAlpha;
        result.transportTransmittance = 1.0 - transportAlpha;
    }
    return result;
}

// ============================================================================
// Single-Layer 2D High Clouds (Cirrus / Altocumulus) - ~3 2D fetches total!
// ============================================================================
float CS25DSampleHighCloudDensity(float2 worldXZ, float scaleM, float2 rotSC, float mip)
{
    float2 p = float2(worldXZ.x * rotSC.x - worldXZ.y * rotSC.y,
                      worldXZ.x * rotSC.y + worldXZ.y * rotSC.x);
    float2 uv = p / scaleM;

    float2 wave = float2(sin(worldXZ.y / 16000.0 + 0.7), cos(worldXZ.x / 16000.0 - 1.1)) * 0.08;
    float4 atlas = CS25D_SAMPLE_REPEAT(_HighCloud2DTex, uv + wave, mip);

    float2 uv2 = float2(uv.x * 0.819 - uv.y * 0.574, uv.x * 0.574 + uv.y * 0.819) * 0.62 + float2(0.37, 0.21);
    float macro2 = CS25D_SAMPLE_REPEAT(_HighCloud2DTex, uv2, mip + 0.5).a;
    float layout = atlas.a * 0.62 + macro2 * 0.38;

    float cov = saturate(_HighCloudCoverage);
    float thresh = lerp(0.84, 0.14, cov);
    float envelope = smoothstep(thresh - 0.22, thresh + 0.22, layout);

    float cirrus = atlas.r;
    float alto = atlas.g;
    float pattern = (_HighCloudStyle < 0.5)
        ? cirrus
        : ((_HighCloudStyle < 1.5) ? alto : max(cirrus * 0.92, alto * 0.78));

    return saturate(envelope * smoothstep(0.10, 0.88, pattern));
}

float4 CS25DEvaluateHighClouds2D(float3 originWS, float3 direction,
    float3 sunDir, float3 sunColor, float3 ambTop, float3 ambSunHoriz,
    float3 moonDir, float3 moonColor, float3 moonAmbTop, float rayFootprint)
{
#if defined(_CLOUDSKY25D_HIGH_CLOUDS)
    if (_HighCloudCoverage <= 0.005 || _HighCloudOpacity <= 0.005 || direction.y <= 0.002)
        return float4(0.0, 0.0, 0.0, 1.0);
    if (_VRChatMirrorMode > 0.5 && _MirrorQuality <= 0.01)
        return float4(0.0, 0.0, 0.0, 1.0);

    float highAlt = max(_HighCloudAltitude, _CloudBase + _CloudThickness + 400.0);
    float startD, endD;
    if (!CS25DCloudLayerRange(originWS, direction, highAlt, highAlt + 500.0, 160000.0, startD, endD))
        return float4(0.0, 0.0, 0.0, 1.0);

    float midD = 0.5 * (startD + endD);
    float3 hitPos = originWS + direction * midD;
    float time = CS25DCloudTime();
    float2 drift = CS25DWindDirXZ() * max(_HighCloudWindSpeed, 0.0) * time;
    float2 worldXZ = hitPos.xz + drift + _CloudSeedOffset.xz;

    float scaleM = max(_HighCloudScale, 2000.0);
    float rotRad = _HighCloudRotation * (CS25D_PI / 180.0);
    float2 rotSC = float2(cos(rotRad), sin(rotRad));
    float footM = max(midD * rayFootprint, 4.0);
    float mip = clamp(log2(max(footM * (1024.0 / scaleM), 1.0)), 0.0, 4.5);

    float density = CS25DSampleHighCloudDensity(worldXZ, scaleM, rotSC, mip);
    float horizFade = lerp(1.0, smoothstep(0.005, 0.16, direction.y), saturate(_HighCloudHorizonFade));
    density *= smoothstep(0.002, 0.045, direction.y) * horizFade;
    if (density <= 0.001)
        return float4(0.0, 0.0, 0.0, 1.0);

    float2 sunXZ = sunDir.xz / max(length(sunDir.xz), 0.001);
    float sunShadowD = CS25DSampleHighCloudDensity(worldXZ + sunXZ * 420.0, scaleM, rotSC, mip + 0.6);
    float tauSun = sunShadowD * saturate(_HighCloudOpacity) * 2.2;
    float selfShadow = 0.62 * exp(-tauSun) + 0.38 * exp(-tauSun * 0.25);

    float cosSun = dot(direction, sunDir);
    float icePhase = 0.18 * CS25DCloudPhase(cosSun, 0.85)
                   + 0.60 * CS25DCloudPhase(cosSun, 0.48)
                   + 0.22 * CS25DCloudPhase(cosSun, -0.18);

    float highTwilight = 1.0 - smoothstep(-0.01, 0.20, sunDir.y);
    float lightResp = max(_HighCloudLightResponse, 0.0);
    float3 sCol = sunColor * max(_SunCloudIntensity, 0.0);
    float3 sunTrans = CS25DSunTransmittanceAtPos(hitPos, sunDir, _AtmosphereAltitude);
    float3 directSun = sCol * sunTrans * selfShadow;

    float2 vXZ = direction.xz;
    float horizAlign = (length(vXZ) > 1e-4 && length(sunDir.xz) > 1e-4)
        ? smoothstep(-0.45, 0.85, dot(normalize(vXZ), normalize(sunDir.xz))) : 0.5;
    float canopyDiff = lerp(0.065, 0.125, highTwilight) * lerp(0.75, 1.25, lightResp);
    float3 color = directSun * (canopyDiff + icePhase * lerp(0.32, 0.48, highTwilight) * lightResp)
                 + ambTop * max(_SunCloudIntensity, 0.0) * 0.68
                 + ambSunHoriz * max(_SunCloudIntensity, 0.0) * (highTwilight * horizAlign * 0.32);

    if (any(moonColor > 0.0))
    {
        float cosMoon = dot(direction, moonDir);
        float moonPhase = 0.25 * CS25DCloudPhase(cosMoon, 0.72) + 0.75 * CS25DCloudPhase(cosMoon, 0.25);
        float mFade = smoothstep(-0.02, 0.15, moonDir.y);
        color += moonColor * max(_MoonCloudIntensity, 0.0) * mFade * (0.045 + moonPhase * 0.28 * lightResp)
               + moonAmbTop * max(_MoonCloudIntensity, 0.0) * 0.60;
    }

    float opticalDepth = density * saturate(_HighCloudOpacity) * lerp(1.8, 0.85, saturate(direction.y * 2.5));
    float trans = exp(-opticalDepth);
    float3 radiance = max(color, 0.0) * _CloudTint.rgb * _HighCloudTint.rgb * (1.0 - trans);
    return float4(radiance, trans);
#else
    return float4(0.0, 0.0, 0.0, 1.0);
#endif
}

// Vertex-stage twilight high-cloud canopy bounce + night starlight ambient coupler
void CS25DApplyCanopyAndStarAmbient(float3 sunDir, float3 sunEnergy,
    float starsEnabled, float starIntensity, float galaxyEnabled, float galaxyIntensity,
    inout float3 ambTop, inout float3 ambSunHoriz, inout float3 ambBot)
{
#if defined(_CLOUDSKY25D_HIGH_CLOUDS)
    if (_HighCloudCoverage > 0.005 && _HighCloudOpacity > 0.005)
    {
        float highTw = (1.0 - smoothstep(-0.075, 0.14, sunDir.y)) * smoothstep(-0.085, -0.042, sunDir.y);
        if (highTw > 0.001)
        {
            float highKm = max((_AtmosphereAltitude + max(_HighCloudAltitude, 6500.0)) * 0.001, 6.5);
            float3 highTrans = CS25DSunTransmittance(highKm, sunDir.y);
            float cover = saturate(_HighCloudCoverage) * saturate(_HighCloudOpacity * 3.2);
            float3 canopyGlow = sunEnergy * highTrans * _HighCloudTint.rgb
                              * (cover * highTw * max(_HighCloudLightResponse, 0.5) * 0.0018);
            ambSunHoriz += canopyGlow * 0.95;
            ambTop += canopyGlow * 0.14;
            ambBot += canopyGlow * 0.18;
        }
    }
#endif

    float starNight = 1.0 - smoothstep(-0.14, -0.035, sunDir.y);
    float starScale = max(_StarCloudIntensity, 0.0) * starNight;
    if (starScale > 0.0001)
    {
        // Subtle natural deep-indigo night sky ambient floor keeps moonless/starry cloud bellies softly readable
        float3 nightFloor = float3(0.0045, 0.0082, 0.0175) * starScale;
        ambTop += nightFloor;
        ambSunHoriz += nightFloor * 0.55;
        ambBot += nightFloor * 0.42;

        if (starsEnabled > 0.5 || galaxyEnabled > 0.5)
        {
            float3 zenithTrans = CS25DSunTransmittance(0.2, 0.85);
            if (starsEnabled > 0.5 && starIntensity > 0.0)
            {
                float3 starAmb = float3(0.38, 0.56, 0.98) * zenithTrans * (0.0022 * starIntensity * starScale);
                ambTop += starAmb;
                ambSunHoriz += starAmb * 0.38;
                ambBot += starAmb * 0.30;
            }
            if (galaxyEnabled > 0.5 && galaxyIntensity > 0.0)
            {
                float3 galAmb = float3(0.54, 0.68, 0.94) * zenithTrans * (0.0024 * galaxyIntensity * starScale);
                ambTop += galAmb;
                ambSunHoriz += galAmb * 0.44;
                ambBot += galAmb * 0.28;
            }
        }
    }
}

#endif
