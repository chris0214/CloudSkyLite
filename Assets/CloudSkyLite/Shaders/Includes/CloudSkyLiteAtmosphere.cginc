#ifndef CLOUDSKY25D_ATMOSPHERE_INCLUDED
#define CLOUDSKY25D_ATMOSPHERE_INCLUDED

// ============================================================================
// CloudSky 2.5D - Physical 4-Band Spectral Atmosphere + 24h Pre-Baked Sky Atlas
//   - Pre-integrated CIE 1931 2-deg 4-band quadrature [380..725 nm]
//   - 24 non-linear sun-elevation slices packed into one RGBAHalf 2D atlas
//     (128 x 1536, ~1.5 MB): 2 texture fetches at runtime -> 0 raymarch steps!
//   - Strict D3D11 SM 5.0 shared samplers (only 2 SamplerStates for entire shader)
// ============================================================================

#define CS25D_PI 3.14159265359
static const float CS25D_PLANET_RADIUS_KM = 6360.0;
static const float CS25D_TOP_RADIUS_KM = 6460.0;
static const float CS25D_HORIZON_DIST_SQ = 6460.0 * 6460.0 - 6360.0 * 6360.0;
static const float CS25D_HORIZON_DIST_MAX = 1132.2543884;

static const float CS25D_ATLAS_SLICES = 24.0;
static const float CS25D_ATLAS_SLICE_H = 64.0;
static const float CS25D_ATLAS_SKY_ROWS = 48.0;

#if defined(SHADER_API_D3D11)
SamplerState cs25d_Linear_Clamp_sampler;
SamplerState cs25d_Trilinear_Repeat_sampler;
#define CS25D_TEX2D(name) Texture2D name
#define CS25D_SAMPLE_CLAMP(tex, uv, mip) (tex).SampleLevel(cs25d_Linear_Clamp_sampler, (uv), (mip))
#define CS25D_SAMPLE_REPEAT(tex, uv, mip) (tex).SampleLevel(cs25d_Trilinear_Repeat_sampler, (uv), (mip))
#else
#define CS25D_TEX2D(name) sampler2D name
#define CS25D_SAMPLE_CLAMP(tex, uv, mip) tex2Dlod((tex), float4((uv), 0.0, (mip)))
#define CS25D_SAMPLE_REPEAT(tex, uv, mip) tex2Dlod((tex), float4((uv), 0.0, (mip)))
#endif

CS25D_TEX2D(_Sky24hAtlasTex);
float4 _Sky24hAtlasTex_TexelSize;
CS25D_TEX2D(_SpectralTransmittanceLUT);
float4 _SpectralTransmittanceLUT_TexelSize;
CS25D_TEX2D(_SpectralMultiScatteringLUT);
float4 _SpectralMultiScatteringLUT_TexelSize;

float _AirDensity;
float _AerosolDensity;
float _OzoneDensity;
float4 _AtmosphereParams; // x: aerosolScaleHeightKm, y: aerosolSSA, z: solarDiskOptics, w: reserved
float _AtmosphereAltitude;
float4 _GroundColor;
float _TwilightAutoExposure;
float _TwilightBlueClarity;

// ----------------------------------------------------------------------------
// 4-Band Spectral Color Reconstruction (CIE 1931 -> Linear sRGB D65)
// ----------------------------------------------------------------------------
float4 CS25DSpectralRGBTo4Band(float3 rgb)
{
    rgb = saturate(rgb);
    return float4(
        rgb.r,
        0.28 * rgb.r + 0.72 * rgb.g,
        0.54 * rgb.g + 0.46 * rgb.b,
        0.04 * rgb.g + 0.96 * rgb.b);
}

float3 CS25DSpectralToRGB(float4 spectrum)
{
    return float3(
        dot(float4( 0.66714122,  0.61653275, -0.32171290,  0.03803893), spectrum),
        dot(float4(-0.04500709,  0.67115691,  0.43884161, -0.06499144), spectrum),
        dot(float4(-0.01112712, -0.11003088,  0.13671324,  0.98444476), spectrum));
}

float3 CS25DSpectralUnitSolarRGB(float4 relativeSpectrum)
{
    return max(CS25DSpectralToRGB(relativeSpectrum), 0.0);
}

// ----------------------------------------------------------------------------
// Non-linear Sun-Elevation <-> 24h Atlas Slice Mapping
// Concentrates ~10 of 24 slices across [-6.2 deg .. +8.0 deg] twilight/sunset.
// ----------------------------------------------------------------------------
float CS25DSunYToAtlasU(float sunY)
{
    const float k = 0.015;
    const float sk = 0.122474487;
    const float fMin = -0.36229523; // -(sqrt(0.22 + 0.015) - sqrt(0.015))
    const float fMax =  0.89487481; // +(sqrt(1.02 + 0.015) - sqrt(0.015))
    float d = clamp(sunY, -0.24, 1.00) + 0.02;
    float f = (d >= 0.0) ? (sqrt(d + k) - sk) : -(sqrt(-d + k) - sk);
    return saturate((f - fMin) / (fMax - fMin));
}

float CS25DAtlasUToSunY(float u)
{
    const float k = 0.015;
    const float sk = 0.122474487;
    const float fMin = -0.36229523;
    const float fMax =  0.89487481;
    float f = lerp(fMin, fMax, saturate(u));
    float mag = abs(f) + sk;
    float d = (f >= 0.0) ? (mag * mag - k) : -(mag * mag - k);
    return clamp(d - 0.02, -0.24, 1.00);
}

// ----------------------------------------------------------------------------
// Atmospheric Medium & Spherical Geometry
// ----------------------------------------------------------------------------
void CS25DSpectralMedium(float heightKm, out float4 molecularScattering,
    out float4 aerosolScattering, out float4 extinction)
{
    float height = max(heightKm, 0.0);
    molecularScattering = float4(0.00668813, 0.00993950, 0.01636516, 0.02686574)
        * exp(-0.07771971 * pow(height, 1.16364243)) * max(_AirDensity, 0.0);
    float logHeight = log(max(height, 1e-4));
    float ozoneProfile = exp(-(logHeight - 3.22261) * (logHeight - 3.22261) * 5.55555555 - logHeight);
    float4 ozoneAbsorption = float4(0.03732409, 0.04627869, 0.01827928, 0.00382872)
        * ozoneProfile * max(_OzoneDensity, 0.0);
    float aeroScaleH = (_AtmosphereParams.x > 0.05) ? clamp(_AtmosphereParams.x, 0.30, 3.50) : 0.80;
    float aeroSSA = (_AtmosphereParams.y > 0.05) ? clamp(_AtmosphereParams.y, 0.70, 0.999) : 0.972;
    float aerosolProfile = (exp(-height / aeroScaleH) + 1.46188144e-14) * max(_AerosolDensity, 0.0);
    float4 aeroExtBase = float4(0.02224650, 0.02439897, 0.02744995, 0.03084093) * aerosolProfile;
    aerosolScattering = aeroExtBase * aeroSSA;
    float4 aerosolAbsorption = aeroExtBase * (1.0 - aeroSSA) * float4(0.84, 0.94, 1.06, 1.18);
    extinction = molecularScattering + aerosolScattering + aerosolAbsorption + ozoneAbsorption;
}

bool CS25DSpectralPlanetOccludes(float heightKm, float cosine)
{
    float height = max(heightKm, 0.0);
    float radius = CS25D_PLANET_RADIUS_KM + height;
    float horizon = -sqrt(height * (2.0 * CS25D_PLANET_RADIUS_KM + height)) / radius;
    return cosine < 0.0 && cosine <= horizon;
}

float CS25DSpectralRayExit(float3 origin, float3 direction)
{
    float b = dot(origin, direction);
    float radius = length(origin);
    float c = (radius - CS25D_TOP_RADIUS_KM) * (radius + CS25D_TOP_RADIUS_KM);
    return max(0.0, -b + sqrt(max(b * b - c, 0.0)));
}

bool CS25DSpectralGroundDistance(float3 origin, float3 direction, out float distanceKm)
{
    distanceKm = 0.0;
    float b = dot(origin, direction);
    float radius = length(origin);
    float c = (radius - CS25D_PLANET_RADIUS_KM) * (radius + CS25D_PLANET_RADIUS_KM);
    float discriminant = b * b - c;
    if (b >= 0.0 || discriminant < 0.0)
        return false;
    distanceKm = max(0.0, c / max(-b + sqrt(discriminant), 1e-6));
    return true;
}

float2 CS25DSpectralTransmittanceParamsToUv(float heightKm, float cosine)
{
    float height = clamp(heightKm, 0.0, CS25D_TOP_RADIUS_KM - CS25D_PLANET_RADIUS_KM);
    float radius = CS25D_PLANET_RADIUS_KM + height;
    float rho = sqrt(max(height * (2.0 * CS25D_PLANET_RADIUS_KM + height), 0.0));
    float discriminant = radius * radius * (cosine * cosine - 1.0) + CS25D_TOP_RADIUS_KM * CS25D_TOP_RADIUS_KM;
    float d = max(0.0, -radius * cosine + sqrt(max(discriminant, 0.0)));
    float dMin = CS25D_TOP_RADIUS_KM - radius;
    float dMax = rho + CS25D_HORIZON_DIST_MAX;
    return float2(
        saturate((d - dMin) / max(dMax - dMin, 1e-5)),
        saturate(rho / CS25D_HORIZON_DIST_MAX));
}

float CS25DSpectralSunCosineToMultiScatteringU(float sunCosine)
{
    sunCosine = clamp(sunCosine, -1.0, 1.0);
    float absMu = abs(sunCosine);
    float warped = (sqrt(0.1225 + 5.4 * absMu) - 0.35) * 0.5;
    return saturate(0.5 + 0.5 * (sunCosine >= 0.0 ? warped : -warped));
}

float4 CS25DSpectralAnalyticTransmittanceFallback(float grazingCos)
{
    return exp(-float4(0.08, 0.12, 0.19, 0.29) / max(grazingCos, 0.03));
}

float4 CS25DSpectralLookupTransmittance(float heightKm, float cosine)
{
    if (CS25DSpectralPlanetOccludes(heightKm, cosine))
        return 0.0;
    if (_SpectralTransmittanceLUT_TexelSize.z <= 4.0)
        return CS25DSpectralAnalyticTransmittanceFallback(cosine);
    float2 uv = CS25DSpectralTransmittanceParamsToUv(heightKm, cosine);
    uv = uv * (1.0 - _SpectralTransmittanceLUT_TexelSize.xy) + 0.5 * _SpectralTransmittanceLUT_TexelSize.xy;
    return CS25D_SAMPLE_CLAMP(_SpectralTransmittanceLUT, uv, 0.0);
}

float4 CS25DSpectralLookupSolarTransmittance(float heightKm, float cosine)
{
    float height = max(heightKm, 0.0);
    float radius = CS25D_PLANET_RADIUS_KM + height;
    float horizon = -sqrt(height * (2.0 * CS25D_PLANET_RADIUS_KM + height)) / radius;
    const float solarSinHalf = 0.00465; // +/-0.2665 deg solar disk penumbra
    float penumbra = smoothstep(horizon - solarSinHalf, horizon + solarSinHalf, cosine);
    if (penumbra <= 1e-5)
        return 0.0;
    float grazingCos = max(cosine, horizon + 1e-4);
    if (_SpectralTransmittanceLUT_TexelSize.z <= 4.0)
        return CS25DSpectralAnalyticTransmittanceFallback(grazingCos) * penumbra;
    float2 uv = CS25DSpectralTransmittanceParamsToUv(height, grazingCos);
    uv = uv * (1.0 - _SpectralTransmittanceLUT_TexelSize.xy) + 0.5 * _SpectralTransmittanceLUT_TexelSize.xy;
    return CS25D_SAMPLE_CLAMP(_SpectralTransmittanceLUT, uv, 0.0) * penumbra;
}

float4 CS25DSpectralMultipleScattering(float heightKm, float sunCosine)
{
    float4 result = 0.018 * saturate(sunCosine + 0.25) * float4(0.85, 0.92, 1.00, 1.15);
    if (_SpectralMultiScatteringLUT_TexelSize.z > 4.0)
    {
        float2 uv = float2(
            CS25DSpectralSunCosineToMultiScatteringU(sunCosine),
            saturate(sqrt(max(heightKm, 0.0) / 100.0)));
        uv = uv * (1.0 - _SpectralMultiScatteringLUT_TexelSize.xy) + 0.5 * _SpectralMultiScatteringLUT_TexelSize.xy;
        result = CS25D_SAMPLE_CLAMP(_SpectralMultiScatteringLUT, uv, 0.0);
    }
    return result;
}

float4 CS25DSpectralIntegralFactor(float4 tau)
{
    float4 exact = (1.0 - exp(-tau)) / max(tau, 1e-6);
    float4 thin = 1.0 - tau * 0.5 + tau * tau / 6.0;
    return lerp(thin, exact, step(0.001, tau));
}

float CS25DSpectralRayleighPhase(float cosine)
{
    // Bucholtz (1995) King depolarization factor rho = 0.0279
    return (3.0 / (16.0 * CS25D_PI)) * (0.9721 + 1.0279 * cosine * cosine);
}

float CS25DSpectralMiePhase(float cosine)
{
    // Jendersie & d'Eon (SIGGRAPH 2023) HG-Draine dual-lobe aerosol phase
    const float gHG = 0.72;
    const float gD = 0.36;
    const float alphaD = 2.0;
    const float wD = 0.30;
    float pHG = (1.0 - gHG * gHG) / (4.0 * CS25D_PI * pow(max(1.0 + gHG * gHG - 2.0 * gHG * cosine, 1e-4), 1.5));
    float dDenom = pow(max(1.0 + gD * gD - 2.0 * gD * cosine, 1e-4), 1.5);
    float pDraine = (1.0 - gD * gD) * (1.0 + alphaD * cosine * cosine)
                  / (4.0 * CS25D_PI * dDenom * (1.0 + alphaD * (1.0 + 2.0 * gD * gD) / 3.0));
    return lerp(pHG, pDraine, wD);
}

// Direct spectral sky integration (used during offline 24h atlas baking and as pre-bake fallback)
float3 CS25DSpectralEvaluateAtmosphere(float3 direction, float3 sunDirection,
    float observerHeightKm, int sampleCount, float3 groundAlbedoRGB)
{
    direction = normalize(direction);
    sunDirection = normalize(sunDirection);
    float heightKm = clamp(observerHeightKm, 0.001, 99.0);
    float3 origin = float3(0.0, CS25D_PLANET_RADIUS_KM + heightKm, 0.0);
    float rayLength = CS25DSpectralRayExit(origin, direction);
    float groundDistance;
    bool hitsGround = CS25DSpectralGroundDistance(origin, direction, groundDistance);
    if (hitsGround)
        rayLength = min(rayLength, groundDistance);

    int steps = clamp(sampleCount, 4, 48);
    float cosine = clamp(dot(direction, sunDirection), -1.0, 1.0);
    float phaseR = CS25DSpectralRayleighPhase(cosine);
    float phaseM = CS25DSpectralMiePhase(cosine);
    float4 radiance = 0.0;
    float4 transmittance = 1.0;

    [loop]
    for (int s = 0; s < 48; ++s)
    {
        if (s >= steps)
            break;
        float u0 = (float)s / (float)steps;
        float u1 = (float)(s + 1) / (float)steps;
        // Hybrid linear + quadratic stepping preserves 25km stratosphere ozone resolution at twilight
        float t0 = rayLength * (0.38 * u0 + 0.62 * u0 * u0);
        float t1 = rayLength * (0.38 * u1 + 0.62 * u1 * u1);
        float segLen = t1 - t0;
        float3 pos = origin + direction * (0.5 * (t0 + t1));
        float r = length(pos);
        float h = max(r - CS25D_PLANET_RADIUS_KM, 0.0);
        float sunMu = dot(pos / r, sunDirection);
        float4 mol, aero, ext;
        CS25DSpectralMedium(h, mol, aero, ext);
        float4 sunTrans = CS25DSpectralLookupSolarTransmittance(h, sunMu);
        float4 multiScat = CS25DSpectralMultipleScattering(h, sunMu);
        float4 source = (mol * phaseR + aero * phaseM) * sunTrans + (mol + aero) * multiScat;
        float4 tau = ext * segLen;
        radiance += transmittance * source * segLen * CS25DSpectralIntegralFactor(tau);
        transmittance *= exp(-tau);
    }

    if (hitsGround)
    {
        float3 gNormal = normalize(origin + direction * rayLength);
        float gSunMu = dot(gNormal, sunDirection);
        float4 gAlbedo = CS25DSpectralRGBTo4Band(groundAlbedoRGB);
        float4 gDirect = CS25DSpectralLookupSolarTransmittance(0.001, gSunMu) * (max(gSunMu, 0.0) / CS25D_PI);
        float4 gMulti = CS25DSpectralMultipleScattering(0.001, gSunMu);
        radiance += transmittance * gAlbedo * (gDirect + gMulti);
    }

    return CS25DSpectralUnitSolarRGB(radiance);
}

// Lightweight analytic fallback used ONLY before the 24h atlas is baked (avoids inlining raymarch loops)
float3 CS25DAnalyticSkyFallback(float3 direction, float3 sunDirection)
{
    float day = smoothstep(-0.08, 0.28, sunDirection.y);
    float twi = smoothstep(-0.14, 0.02, sunDirection.y) * (1.0 - smoothstep(0.02, 0.24, sunDirection.y));
    float y = saturate(direction.y);
    float3 zenith = lerp(float3(0.008, 0.015, 0.042), float3(0.032, 0.078, 0.195), day);
    float3 horizDay = float3(0.11, 0.17, 0.26) * day;
    float sunGlow = pow(saturate(dot(direction, sunDirection)), 6.0);
    float3 horizTwi = (float3(0.28, 0.11, 0.04) * (0.45 + 1.4 * sunGlow) + float3(0.03, 0.05, 0.12)) * twi;
    float horizW = pow(1.0 - y, 3.2);
    return max(lerp(zenith, horizDay + horizTwi, horizW), 0.0);
}

// ----------------------------------------------------------------------------
// Fast 24-Hour Atlas Lookup (2 x 2D fetches -> 0 raymarch steps!)
// ----------------------------------------------------------------------------
float3 CS25DSampleSky24h(float3 direction, float3 sunDirection, float observerHeightKm, float3 groundAlbedoRGB)
{
    direction = normalize(direction);
    sunDirection = normalize(sunDirection);
    float3 result = 0.0;

    if (_Sky24hAtlasTex_TexelSize.z <= 4.0)
    {
        result = CS25DAnalyticSkyFallback(direction, sunDirection);
    }
    else
    {
        float viewHorizLen = length(direction.xz);
        float sunHorizLen = length(sunDirection.xz);
        float cosAzimuth = (viewHorizLen > 1e-5 && sunHorizLen > 1e-5)
            ? clamp(dot(direction.xz, sunDirection.xz) / max(viewHorizLen * sunHorizLen, 1e-6), -1.0, 1.0)
            : 1.0;

        float heightKm = clamp(observerHeightKm, 0.001, 20.0);
        float radius = CS25D_PLANET_RADIUS_KM + heightKm;
        float horizonMu = -sqrt(heightKm * (2.0 * CS25D_PLANET_RADIUS_KM + heightKm)) / radius;
        float horizonZenith = acos(horizonMu);
        float zenith = acos(clamp(direction.y, -1.0, 1.0));

        float localRow;
        if (direction.y >= horizonMu)
        {
            float coord = 1.0 - sqrt(saturate(1.0 - zenith / max(horizonZenith, 1e-4)));
            localRow = clamp(coord * (CS25D_ATLAS_SKY_ROWS - 1.0) + 0.5, 0.5, CS25D_ATLAS_SKY_ROWS - 0.5);
        }
        else
        {
            float groundRows = CS25D_ATLAS_SLICE_H - CS25D_ATLAS_SKY_ROWS;
            float coord = sqrt(saturate((zenith - horizonZenith) / max(CS25D_PI - horizonZenith, 1e-4)));
            localRow = CS25D_ATLAS_SKY_ROWS + clamp(coord * (groundRows - 1.0) + 0.5, 0.5, groundRows - 0.5);
        }

        float u = acos(cosAzimuth) / CS25D_PI;
        u = u * (1.0 - _Sky24hAtlasTex_TexelSize.x) + 0.5 * _Sky24hAtlasTex_TexelSize.x;

        float atlasU = CS25DSunYToAtlasU(sunDirection.y);
        float sliceF = atlasU * (CS25D_ATLAS_SLICES - 1.0);
        float s0 = floor(sliceF);
        float s1 = min(s0 + 1.0, CS25D_ATLAS_SLICES - 1.0);
        float fracS = sliceF - s0;

        float invTotalH = 1.0 / (CS25D_ATLAS_SLICES * CS25D_ATLAS_SLICE_H);
        float v0 = (s0 * CS25D_ATLAS_SLICE_H + localRow) * invTotalH;
        float v1 = (s1 * CS25D_ATLAS_SLICE_H + localRow) * invTotalH;

        float3 c0 = CS25D_SAMPLE_CLAMP(_Sky24hAtlasTex, float2(u, v0), 0.0).rgb;
        float3 c1 = CS25D_SAMPLE_CLAMP(_Sky24hAtlasTex, float2(u, v1), 0.0).rgb;
        float nightFade = smoothstep(-0.26, -0.22, sunDirection.y);
        result = max(lerp(c0, c1, fracS) * nightFade, 0.0);

        // Physical Chappuis-band stratospheric ozone Blue Hour enrichment (-0.6 deg .. -8.5 deg):
        // Strips muddy yellow-grey lower-troposphere haze while preserving the slender warm sunset horizon ribbon!
        // Note: CS25DSampleSky24h is unit-solar (multiplied later by _SunIntensity ~14 and Exposure ~3), so keep values in unit-solar scale!
        float bhIn = 1.0 - smoothstep(-0.038, -0.005, sunDirection.y);
        float bhOut = smoothstep(-0.155, -0.082, sunDirection.y);
        float blueHourBell = bhIn * bhOut * saturate(0.30 + 0.70 * _TwilightBlueClarity);
        if (blueHourBell > 0.001 && direction.y > -0.02)
        {
            float viewY = saturate(direction.y);
            float warmRibbonKeep = (1.0 - smoothstep(0.008, 0.075, viewY)) * smoothstep(-0.10, 0.85, cosAzimuth);
            float domeMask = saturate(1.0 - warmRibbonKeep * 0.92);
            // Chappuis 575-605nm orange-yellow ozone absorption across grazing stratospheric path -> pure royal cobalt!
            float3 chappuisTrans = exp(-blueHourBell * domeMask * float3(1.45, 0.58, 0.02));
            result *= lerp(float3(1.0, 1.0, 1.0), chappuisTrans, domeMask);
            // Unit-solar stratospheric multiple-scattered royal sapphire-cobalt dome (deep indigo zenith -> luminous sapphire mid-sky)
            float midHorizonLift = lerp(1.45, 0.58, pow(viewY, 0.48));
            float3 cobaltDome = float3(0.00028, 0.00105, 0.00385) * (blueHourBell * midHorizonLift * smoothstep(-0.01, 0.05, direction.y));
            result += cobaltDome * lerp(0.25, 1.0, domeMask);
        }
    }
    return result;
}

// ----------------------------------------------------------------------------
// Transmittance, Physical Solar Disk, Horizon Ambient & Aerial Perspective
// ----------------------------------------------------------------------------
float3 CS25DSunTransmittance(float heightKm, float mu)
{
    return saturate(CS25DSpectralUnitSolarRGB(CS25DSpectralLookupSolarTransmittance(heightKm, mu)));
}

float3 CS25DSunTransmittanceAtPos(float3 positionWS, float3 sunDirection, float originAltMeters)
{
    float3 posKm = positionWS * 0.001 + float3(0.0, CS25D_PLANET_RADIUS_KM + originAltMeters * 0.001, 0.0);
    float r = max(length(posKm), CS25D_PLANET_RADIUS_KM + 0.001);
    float hKm = max(r - CS25D_PLANET_RADIUS_KM, 0.001);
    return CS25DSunTransmittance(hKm, dot(posKm / r, sunDirection));
}

float3 CS25DEvaluatePhysicalSolarDisk(float3 direction, float3 sunDirection, float3 sunColor,
    float sunAngularRadiusDeg, float heightKm, float rayFootprint)
{
    float facing = dot(direction, sunDirection);
    if (facing <= 0.85)
        return 0.0;

    float sunRad = max(sunAngularRadiusDeg, 0.02) * 0.01745329252;
    float sinRad = max(sin(sunRad), 1e-5);
    float3 refUp = abs(sunDirection.y) < 0.999 ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
    float3 sunRight = normalize(cross(refUp, sunDirection));
    float3 sunUp = cross(sunDirection, sunRight);

    float opticsAmt = saturate(_AtmosphereParams.z);
    float elevDeg = degrees(asin(clamp(sunDirection.y, -1.0, 1.0)));
    float refractSquashY = lerp(1.0, 1.0 + 0.202 * exp(-max(elevDeg + 0.65, 0.0) * 0.68), opticsAmt);

    float2 localXY = float2(dot(direction, sunRight), dot(direction, sunUp) * refractSquashY) / sinRad;
    float projR = length(localXY);
    float aaWidth = clamp(max(rayFootprint / sinRad, 0.010), 0.010, 0.14);
    float diskMask = 1.0 - smoothstep(1.0 - aaWidth, 1.0 + aaWidth, projR);
    if (diskMask <= 0.0)
        return 0.0;

    float hClamped = max(heightKm, 0.001);
    float horizonMu = -sqrt(hClamped * (2.0 * CS25D_PLANET_RADIUS_KM + hClamped)) / (CS25D_PLANET_RADIUS_KM + hClamped);
    float horizAA = max(rayFootprint * 1.25, 0.00035);
    float horizonMask = smoothstep(horizonMu - horizAA, horizonMu + horizAA, direction.y);
    if (horizonMask <= 0.0)
        return 0.0;

    float muLimb = sqrt(max(1.0 - min(projR * projR, 1.0), 1e-4));
    float4 limbProfile = lerp(float4(1.0, 1.0, 1.0, 1.0),
        pow(muLimb, float4(0.42, 0.51, 0.62, 0.76)) * float4(1.210, 1.255, 1.310, 1.380),
        opticsAmt);
    float4 rayTrans4 = CS25DSpectralLookupTransmittance(hClamped, max(direction.y, horizonMu + 1e-4));
    return sunColor * CS25DSpectralUnitSolarRGB(limbProfile * rayTrans4) * (diskMask * horizonMask * refractSquashY);
}

// Fast 2-step spectral aerial perspective for distant horizon clouds
void CS25DEvaluateAerialPerspectiveFast(float3 originWS, float3 direction, float3 sunDirection,
    float originAltMeters, float distanceMeters, float strength,
    out float3 transmissionRGB, out float3 inscatterRGB)
{
    transmissionRGB = 1.0;
    inscatterRGB = 0.0;
    strength = clamp(strength, 0.0, 4.0);
    if (strength <= 0.001 || distanceMeters <= 10.0)
        return;

    float3 originKm = originWS * 0.001 + float3(0.0, CS25D_PLANET_RADIUS_KM + originAltMeters * 0.001, 0.0);
    float rayLenKm = min(distanceMeters * 0.001, CS25DSpectralRayExit(originKm, direction));
    if (rayLenKm <= 0.001)
        return;

    float cosine = clamp(dot(direction, sunDirection), -1.0, 1.0);
    float phaseR = CS25DSpectralRayleighPhase(cosine);
    float phaseM = CS25DSpectralMiePhase(cosine);
    float4 trans4 = 1.0;
    float4 rad4 = 0.0;

    // 2 quadrature nodes (0.28 and 0.78 of path) keep aerial haze fast & accurate for clouds
    const float segStarts[2] = { 0.0, 0.44 };
    const float segEnds[2]   = { 0.44, 1.0 };
    [unroll]
    for (int s = 0; s < 2; ++s)
    {
        float d0 = rayLenKm * segStarts[s];
        float d1 = rayLenKm * segEnds[s];
        float segLen = d1 - d0;
        float3 pos = originKm + direction * (0.5 * (d0 + d1));
        float r = length(pos);
        float h = max(r - CS25D_PLANET_RADIUS_KM, 0.0);
        float sunMu = dot(pos / r, sunDirection);
        float4 mol, aero, ext;
        CS25DSpectralMedium(h, mol, aero, ext);
        float4 sunT = CS25DSpectralLookupSolarTransmittance(h, sunMu);
        float4 multi = CS25DSpectralMultipleScattering(h, sunMu);
        float4 src = ((mol * phaseR + aero * phaseM) * sunT + (mol + aero) * multi) * strength;
        float4 tau = ext * strength * segLen;
        rad4 += trans4 * src * segLen * CS25DSpectralIntegralFactor(tau);
        trans4 *= exp(-tau);
    }

    transmissionRGB = saturate(float3(trans4.x, trans4.y, lerp(trans4.z, trans4.w, 0.45)));
    inscatterRGB = CS25DSpectralUnitSolarRGB(rad4);
}

void CS25DGetHorizonSampleDirections(float3 lightDirection, out float3 sunHorizonDir, out float3 antiSunHorizonDir)
{
    float2 horizXZ = lightDirection.xz;
    float horizLen = length(horizXZ);
    float2 unitXZ = (horizLen > 1e-4) ? (horizXZ / horizLen) : float2(0.0, 1.0);
    float sunHorizY = lerp(0.018, 0.075, smoothstep(-0.045, 0.12, lightDirection.y));
    float antiHorizY = lerp(0.055, 0.115, smoothstep(-0.045, 0.12, lightDirection.y));
    sunHorizonDir = normalize(float3(unitXZ.x, sunHorizY, unitXZ.y));
    antiSunHorizonDir = normalize(float3(-unitXZ.x, antiHorizY, -unitXZ.y));
}

float CS25DTwilightExposureMultiplier(float sunY, float autoStrength, float nightSourceActive)
{
    autoStrength = saturate(autoStrength);
    if (autoStrength <= 0.0001)
        return 1.0;
    float tDusk = 1.0 - smoothstep(-0.025, 0.108, sunY);
    float tBlue = 1.0 - smoothstep(-0.100, -0.008, sunY);
    // Dedicated Civil-Twilight Blue Hour bell (-1 deg .. -7.5 deg) lifts Chappuis cobalt sky to luminous clarity
    // while settling back smoothly in deep starry night (<-8.5 deg) so midnight stays dark!
    float blueBell = (1.0 - smoothstep(-0.045, -0.008, sunY)) * smoothstep(-0.150, -0.080, sunY);
    float clarity = saturate(_TwilightBlueClarity);
    float stops = (tDusk * 1.05 + tBlue * (0.85 + clarity * 0.30) + blueBell * (0.45 + clarity * 0.55)) * autoStrength;
    float deepNight = 1.0 - smoothstep(-0.175, -0.105, sunY);
    float nightTarget = 1.42 * autoStrength;
    stops = lerp(stops, nightTarget, deepNight * saturate(nightSourceActive));
    return exp2(stops);
}

float3 CS25DApplyTwilightBlueClarity(float3 linearColor, float sunY, float clarity)
{
    clarity = saturate(clarity);
    float twilight = (1.0 - smoothstep(-0.006, 0.11, sunY)) * clarity;
    if (twilight <= 0.0001)
        return linearColor;
    float deepCivil = (1.0 - smoothstep(-0.085, -0.012, sunY)) * smoothstep(-0.165, -0.095, sunY) * twilight;
    float3 coolWB = float3(
        linearColor.r * 0.80 + linearColor.b * 0.018,
        linearColor.g * 0.98 + linearColor.b * 0.065,
        linearColor.b * 1.24 + linearColor.g * 0.055);
    float3 c = lerp(linearColor, coolWB, deepCivil * 0.62);
    float blueDom = saturate((c.b - c.r * 1.05) / max(c.b, 1e-5));
    c.g = lerp(c.g, max(c.g, c.b * lerp(0.24, 0.33, clarity)), twilight * blueDom * 0.60);
    c.r = lerp(c.r, max(c.r, c.b * 0.048), twilight * blueDom * 0.40);
    return max(c, 0.0);
}

#endif
