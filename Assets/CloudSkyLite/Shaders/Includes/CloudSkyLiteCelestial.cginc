#ifndef CLOUDSKY25D_CELESTIAL_INCLUDED
#define CLOUDSKY25D_CELESTIAL_INCLUDED

// ============================================================================
// CloudSky 2.5D - Moon, Lunar Corona, Stars/Milky Way, and Double Rainbow
//   - Zero fwidth/ddx/ddy inside dynamic branches (D3D11 fxc safe!)
//   - Reuses shared cs25d_Linear_Clamp_sampler / cs25d_Trilinear_Repeat_sampler
//   - Compatible with CloudSky's HYG v4.4 _RealStarData (.Load = 0 samplers)
//     AND built-in procedural starfield + Milky Way fallback!
// ============================================================================

CS25D_TEX2D(_MoonAlbedoTex);
float _MoonEnabled;
float _AutoOppositeMoon;
float4 _MoonDirection;
float4 _MoonColor;
float _MoonIntensity;
float _MoonDiskIntensity;
float _MoonAngularRadius;
float _MoonRotation;
float _LunarCoronaStrength;

#if defined(_CLOUDSKY25D_STARS)
float _StarsEnabled;
float _StarSource; // 0 = Procedural, 1 = Real HYG Catalog
float _StarIntensity;
float _StarDensity;
float _StarSize;
float _StarScintillation;
float _StarSeed;
float _StarLimitMagnitude;
float4 _StarRotation;
float _StarsAutoVisibility;

float _GalaxyEnabled;
float _GalaxyIntensity;
float _GalaxySaturation;
float _GalaxyContrast;
float4 _WorldToEquatorial0;
float4 _WorldToEquatorial1;
float4 _WorldToEquatorial2;

#if defined(SHADER_API_D3D11)
Texture2D _RealStarData;
#else
sampler2D _RealStarData;
#endif
float4 _RealStarData_TexelSize;
CS25D_TEX2D(_ObservedGalaxyTex);
float4 _ObservedGalaxyTex_TexelSize;
#endif

// Rainbow uniforms (0 texture fetches!)
float _RainbowEnabled;
float _RainbowIntensity;
float _SecondaryRainbowIntensity;
float _RainbowWidth;
float4 _RainbowPose; // x: azimuth offset deg, y: elevation offset deg, z: roll deg, w: arc span deg (360=full)

// ----------------------------------------------------------------------------
// Physical Moon Disk & Phase (Lommel-Seeliger + Jensen Opposition Backscatter)
// ----------------------------------------------------------------------------
float3 CS25DResolveMoonDirection(float3 sunDir)
{
    if (_AutoOppositeMoon > 0.5)
    {
        // Natural slight orbital inclination so the moon isn't locked strictly in Earth's eclipse shadow
        float3 opp = float3(-sunDir.x, -sunDir.y, -sunDir.z);
        float3 tilted = normalize(opp + float3(0.08, 0.14, -0.06));
        return tilted;
    }
    return normalize(_MoonDirection.xyz + float3(0.0, 1e-6, 0.0));
}

float CS25DMoonReflectance(float mu0, float mu, float phaseAngle)
{
    mu0 = max(mu0, 0.0);
    mu = max(mu, 0.0);
    if (mu0 <= 0.0 || mu <= 0.0)
        return 0.0;
    float backscatter = 1.0;
    if (phaseAngle < 0.5 * CS25D_PI)
    {
        float x = 0.6 / max(tan(phaseAngle), 1e-5);
        float atten = exp(-x);
        float integ = (x < 0.001) ? (1.0 - 0.5 * x + x * x / 6.0) : ((1.0 - atten) / x);
        backscatter = 2.0 - 0.5 * integ * (3.0 - atten);
    }
    float c = cos(phaseAngle);
    float phase = (sin(phaseAngle) + (CS25D_PI - phaseAngle) * c) / CS25D_PI
                + 0.1 * (1.0 - 0.5 * c) * (1.0 - 0.5 * c);
    return 2.0 * mu0 / max(mu0 + mu, 1e-5) * backscatter * phase / 2.05;
}

float CS25DMoonOcclusion(float3 direction, float3 moonDir, float rayFootprint)
{
    if (dot(direction, moonDir) <= 0.0)
        return 0.0;
    float3 refUp = abs(moonDir.y) < 0.999 ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
    float3 right = normalize(cross(refUp, moonDir));
    float3 up = cross(moonDir, right);
    float radius = sin(clamp(_MoonAngularRadius, 0.05, 5.0) * (CS25D_PI / 180.0));
    float projR = length(float2(dot(direction, right), dot(direction, up))) / max(radius, 1e-5);
    float edgeW = max(rayFootprint / max(radius, 1e-5), 0.002);
    return 1.0 - smoothstep(1.0 - edgeW, 1.0 + edgeW, projR);
}

float3 CS25DMoonDisk(float3 direction, float3 moonDir, float3 sunDir, float heightKm, float rayFootprint)
{
    float facing = dot(direction, moonDir);
    if (facing <= 0.0)
        return 0.0;

    float3 refUp = abs(moonDir.y) < 0.999 ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
    float3 right = normalize(cross(refUp, moonDir));
    float3 up = cross(moonDir, right);
    float radius = sin(clamp(_MoonAngularRadius, 0.05, 5.0) * (CS25D_PI / 180.0));
    float2 transverse = float2(dot(direction, right), dot(direction, up));
    float projR = length(transverse) / max(radius, 1e-5);
    float edgeW = max(rayFootprint / max(radius, 1e-5), 0.002);
    float disk = 1.0 - smoothstep(1.0 - edgeW, 1.0 + edgeW, projR);
    if (disk <= 0.0)
        return 0.0;

    float tSq = dot(transverse, transverse);
    float root = sqrt(max(radius * radius - tSq, 0.0));
    float dist = facing - root;
    float2 tanN = transverse * dist / max(radius, 1e-5);
    float nearN = (tSq + facing * root) / max(radius, 1e-5);
    float3 localN = normalize(float3(tanN, nearN));
    float3 worldN = localN.x * right + localN.y * up - localN.z * moonDir;

    // Slight phase offset so auto-opposite moon shows gentle 3D lunar relief instead of flat disc
    float3 surfaceSun = normalize(sunDir + float3(0.18, 0.06, -0.14));
    float phaseAngle = acos(clamp(dot(-moonDir, surfaceSun), -1.0, 1.0));
    float refl = CS25DMoonReflectance(dot(worldN, surfaceSun), dot(worldN, -direction), phaseAngle);

    float rot = _MoonRotation * (CS25D_PI / 180.0);
    float sR, cR;
    sincos(rot, sR, cR);
    float2 rXY = float2(localN.x * cR + localN.y * sR, localN.y * cR - localN.x * sR);
    float2 uv = float2(0.5 + atan2(rXY.x, localN.z) / (2.0 * CS25D_PI),
                       0.5 + asin(clamp(rXY.y, -1.0, 1.0)) / CS25D_PI);
    float moonMip = clamp(log2(max(edgeW * 256.0, 1.0)), 0.0, 6.0);
    float3 albedo = CS25D_SAMPLE_CLAMP(_MoonAlbedoTex, saturate(uv), moonMip).rgb;

    float horizonMask = smoothstep(-0.015, 0.015, direction.y);
    return albedo * refl * disk * horizonMask * max(_MoonDiskIntensity, 0.0) * _MoonColor.rgb
         * CS25DSunTransmittance(heightKm, max(direction.y, 0.001));
}

float3 CS25DLunarCorona(float3 direction, float3 moonDir, float3 moonColor, float heightKm, float highTau)
{
    if (_LunarCoronaStrength <= 0.005 || direction.y < -0.01)
        return 0.0;
    float mCos = clamp(dot(direction, moonDir), -1.0, 1.0);
    float mDeg = degrees(acos(mCos));
    if (mDeg > 11.0)
        return 0.0;
    float uCor = mDeg / 1.65;
    float3 aureole = float3(1.00, 0.95, 0.85) * exp(-0.5 * uCor * uCor) * 0.32;
    float rRing = exp(-0.5 * pow((uCor - 1.85) / 0.54, 2.0));
    float gRing = exp(-0.5 * pow((uCor - 1.55) / 0.48, 2.0));
    float bRing = exp(-0.5 * pow((uCor - 1.28) / 0.44, 2.0));
    float3 fringe = float3(rRing * 1.08, gRing * 0.94, bRing * 1.12) * 0.14;
    float veil = (0.30 + 0.72 * smoothstep(0.0, 0.12, highTau)) * exp(-highTau * 0.52);
    return moonColor * 1.8 * (aureole + fringe) * (_LunarCoronaStrength * veil * smoothstep(-0.01, 0.04, direction.y))
         * CS25DSunTransmittance(heightKm, max(moonDir.y, 0.02));
}

// Pure cool silver-blue physical lunar Rayleigh + Mie night sky (avoids sampling solar sunset LUT at low moon elevation!)
float3 CS25DEvaluateLunarNightSky(float3 direction, float3 moonDir, float heightKm)
{
    float moonUp = smoothstep(-0.04, 0.16, moonDir.y);
    if (moonUp <= 0.001)
        return 0.0;

    float viewY = max(direction.y, 0.0);
    float cosTheta = clamp(dot(direction, moonDir), -1.0, 1.0);
    float phaseR = (3.0 / (16.0 * CS25D_PI)) * (0.9721 + 1.0279 * cosTheta * cosTheta);
    float gM = 0.62;
    float phaseM = (1.0 - gM * gM) / (4.0 * CS25D_PI * pow(max(1.0 + gM * gM - 2.0 * gM * cosTheta, 0.02), 1.5));

    float airMass = 1.0 / (viewY + 0.18);
    float scatterPath = 1.0 - exp(-0.14 * airMass);
    float horizAtten = lerp(0.52, 1.0, smoothstep(0.0, 0.18, viewY));

    // Cool mesopic purkinje silver-indigo lunar Rayleigh + subtle neutral Mie aureole
    float3 lunarRayleigh = float3(0.048, 0.088, 0.195) * (phaseR * 4.2);
    float3 lunarMie = float3(0.026, 0.032, 0.044) * min(phaseM * 0.55, 0.45);
    return (lunarRayleigh + lunarMie) * (scatterPath * horizAtten * moonUp);
}

// ----------------------------------------------------------------------------
// Stars & Milky Way (Compiled only when _CLOUDSKY25D_STARS is enabled)
// ----------------------------------------------------------------------------
#if defined(_CLOUDSKY25D_STARS)

uint CS25DStarHash(uint v)
{
    v ^= v >> 16;
    v *= 0x7FEB352Du;
    v ^= v >> 15;
    v *= 0x846CA68Bu;
    v ^= v >> 16;
    return v;
}

float CS25DStarUnit(uint v)
{
    return (v & 0x00FFFFFFu) * (1.0 / 16777216.0);
}

float3 CS25DRotateCelestial(float3 dir)
{
    float3 ang = -_StarRotation.xyz * (CS25D_PI / 180.0);
    float3 s, c;
    sincos(ang, s, c);
    dir.xz = float2(c.y * dir.x + s.y * dir.z, -s.y * dir.x + c.y * dir.z);
    dir.yz = float2(c.x * dir.y - s.x * dir.z,  s.x * dir.y + c.x * dir.z);
    dir.xy = float2(c.z * dir.x - s.z * dir.y,  s.z * dir.x + c.z * dir.y);
    return dir;
}

float4 CS25DReadRealStar(float index)
{
#if defined(SHADER_API_D3D11)
    uint idx = (uint)max((int)index, 0);
    uint w = (uint)max((int)_RealStarData_TexelSize.z, 1);
    return _RealStarData.Load(int3((int)(idx % w), (int)(idx / w), 0));
#else
    float2 cell = float2(fmod(index, _RealStarData_TexelSize.z), floor(index / _RealStarData_TexelSize.z));
    return tex2Dlod(_RealStarData, float4((cell + 0.5) * _RealStarData_TexelSize.xy, 0.0, 0.0));
#endif
}

float CS25DRealStarBucket(float3 dir)
{
    float3 a = abs(dir);
    float face;
    float2 uv;
    if (a.x >= a.y && a.x >= a.z)      { face = dir.x >= 0.0 ? 0.0 : 1.0; uv = dir.zy / a.x; }
    else if (a.y >= a.z)               { face = dir.y >= 0.0 ? 2.0 : 3.0; uv = dir.xz / a.y; }
    else                               { face = dir.z >= 0.0 ? 4.0 : 5.0; uv = dir.xy / a.z; }
    float2 cell = clamp(floor((uv * 0.5 + 0.5) * 32.0), 0.0, 31.0);
    return face * 1024.0 + cell.y * 32.0 + cell.x;
}

float CS25DStarTwinkle(float3 seed, float elevY, float animTime)
{
    float sc = max(_StarScintillation, 0.0);
    if (sc <= 0.001)
        return 1.0;
    float airMass = rcp(max(elevY, 0.02) + 0.15);
    float amp = min(sc * pow(airMass, 1.15) * 0.55, 0.65);
    float phase = dot(seed, float3(12.9898, 78.233, 37.719));
    float w = sin(animTime * 4.3 + phase) * 0.6 + sin(animTime * 7.1 + phase * 1.7) * 0.4;
    return exp(amp * w - 0.5 * amp * amp);
}

float3 CS25DStarsRadiance(float3 direction, float rayFootprint, float animTime)
{
    if (_StarsEnabled < 0.5 || _StarIntensity <= 0.0)
        return 0.0;

    float3 worldDir = normalize(direction);
    // Optional real HYG catalog path (compatible with CloudSky's RealSky texture)
    if (_StarSource > 0.5 && _RealStarData_TexelSize.z >= 4.0)
    {
        float3 eqDir = normalize(float3(
            dot(worldDir, _WorldToEquatorial0.xyz),
            dot(worldDir, _WorldToEquatorial1.xyz),
            dot(worldDir, _WorldToEquatorial2.xyz)));
        float4 bucket = CS25DReadRealStar(CS25DRealStarBucket(eqDir));
        float size = clamp(_StarSize, 0.008, 0.08) * (CS25D_PI / 180.0);
        float pixelSig = min(max(rayFootprint, 1e-6) * 0.5, 0.005);
        float var = size * size + pixelSig * pixelSig;
        float3 rad = 0.0;
        int count = min((int)bucket.y, 128);
        [loop]
        for (int idx = 0; idx < 128; ++idx)
        {
            if (idx >= count) break;
            float4 star = CS25DReadRealStar(bucket.x + idx * 2.0);
            if (star.w > _StarLimitMagnitude) break;
            float3 diff = eqDir - star.xyz;
            float d2 = dot(diff, diff);
            if (d2 > 14.0 * var) continue;
            float3 col = CS25DReadRealStar(bucket.x + idx * 2.0 + 1.0).rgb
                       * CS25DStarTwinkle(star.xyz * 50.0, worldDir.y, animTime);
            float flux = 0.000436332 * 0.000436332 * 24.0 * pow(10.0, -0.4 * star.w);
            rad += col * exp(-0.5 * d2 / var) * flux / var;
        }
        return max(rad * _StarIntensity, 0.0);
    }

    // Fast procedural spherical-grid starfield (3x3x3 neighbor shell, 0 textures!)
    if (_StarDensity <= 0.0)
        return 0.0;
    float3 rotDir = CS25DRotateCelestial(worldDir);
    const float shellR = 46.0;
    int3 center = (int3)floor(rotDir * shellR);
    uint seed = (uint)max(_StarSeed, 0.0);
    float prob = saturate(_StarDensity * 0.30);
    float size = clamp(_StarSize, 0.008, 0.08) * (CS25D_PI / 180.0);
    float pixVar = max(rayFootprint * rayFootprint, 1e-12) * 0.25;
    float maxSig = 0.2 / shellR;
    float maxVar = maxSig * maxSig;
    float3 sum = 0.0;

    [loop] for (int z = -1; z <= 1; ++z)
    [loop] for (int y = -1; y <= 1; ++y)
    [loop] for (int x = -1; x <= 1; ++x)
    {
        int3 cell = center + int3(x, y, z);
        uint3 uk = asuint(cell);
        uint key = CS25DStarHash(uk.x * 0x8DA6B343u ^ uk.y * 0xD8163841u ^ uk.z * 0xCB1AB31Fu ^ seed * 0x9E3779B9u);
        uint sel = CS25DStarHash(key ^ 0xAD90777Du);
        if (CS25DStarUnit(sel) >= prob)
            continue;
        float3 cand = (float3)cell + float3(
            CS25DStarUnit(key),
            CS25DStarUnit(CS25DStarHash(key ^ 0xA341316Cu)),
            CS25DStarUnit(CS25DStarHash(key ^ 0xC8013EA4u)));
        float r = length(cand);
        if (abs(r - shellR) > 0.5)
            continue;
        float3 sDir = cand / r;
        float3 diff = rotDir - sDir;
        float d2 = dot(diff, diff);
        float rank = CS25DStarUnit(CS25DStarHash(key ^ 0x7E95761Eu));
        float bright = (rank > 0.996) ? (0.9 + 5.0 * pow((rank - 0.996) / 0.004, 2.0))
                     : ((rank > 0.93) ? (0.08 + 0.72 * pow((rank - 0.93) / 0.066, 2.0))
                                      : (0.008 + 0.052 * rank * rank));
        float var = min(size * size + pixVar, maxVar);
        if (d2 > 14.0 * var)
            continue;
        float colorIdx = CS25DStarUnit(CS25DStarHash(key ^ 0x51F2A91Bu));
        float3 tint = (colorIdx < 0.7)
            ? lerp(float3(0.72, 0.83, 1.0), float3(1.0, 0.98, 0.95), colorIdx / 0.7)
            : lerp(float3(1.0, 0.98, 0.95), float3(1.0, 0.80, 0.60), (colorIdx - 0.7) / 0.3);
        tint /= dot(tint, float3(0.2126, 0.7152, 0.0722));
        float flux = 0.000436332 * 0.000436332 * 9.5 * bright;
        float tw = CS25DStarTwinkle(sDir * 25.0, worldDir.y, animTime);
        sum += tint * (exp(-0.5 * d2 / max(var, 1e-12)) * flux / max(var, 1e-12) * tw);
    }
    return max(sum * _StarIntensity, 0.0);
}

float3 CS25DGalaxyRadiance(float3 direction, float rayFootprint)
{
    if (_GalaxyEnabled < 0.5 || _GalaxyIntensity <= 0.0)
        return 0.0;

    float3 worldDir = normalize(direction);
    if (_ObservedGalaxyTex_TexelSize.z > 4.0)
    {
        float3 eqDir = normalize(float3(
            dot(worldDir, _WorldToEquatorial0.xyz),
            dot(worldDir, _WorldToEquatorial1.xyz),
            dot(worldDir, _WorldToEquatorial2.xyz)));
        // J2000 Equatorial -> Galactic basis
        float3 gal;
        gal.x = dot(eqDir, float3(-0.0548755604, -0.8734370902, -0.4838350155));
        gal.y = dot(eqDir, float3( 0.4941094279, -0.4448296300,  0.7469822445));
        gal.z = dot(eqDir, float3(-0.8676661490, -0.1980763734,  0.4559837762));
        float2 uv = float2(atan2(gal.y, gal.x) / (2.0 * CS25D_PI) + 0.5,
                           clamp(asin(clamp(gal.z, -1.0, 1.0)) / CS25D_PI + 0.5, 0.002, 0.998));
        float mip = clamp(log2(max(rayFootprint * _ObservedGalaxyTex_TexelSize.z / (2.0 * CS25D_PI), 1.0)), 0.0, 5.0);
        float3 col = max(CS25D_SAMPLE_REPEAT(_ObservedGalaxyTex, uv, mip).rgb, 0.0);
        float luma = dot(col, float3(0.2126, 0.7152, 0.0722));
        col = max(lerp(luma.xxx, col, _GalaxySaturation), 0.0);
        col = pow(max(col, 1e-6), _GalaxyContrast);
        return col * (_GalaxyIntensity * 0.012);
    }

    // Procedural fallback Milky Way band if no panorama texture is assigned
    float3 d = CS25DRotateCelestial(worldDir);
    float3 galAxis = normalize(float3(-0.55, 0.62, 0.56));
    float lat = dot(d, galAxis);
    float band = exp(-lat * lat * 18.0);
    float core = exp(-dot(d - normalize(float3(0.55, 0.45, -0.70)), d - normalize(float3(0.55, 0.45, -0.70))) * 3.5);
    float dust = 1.0 - 0.55 * exp(-lat * lat * 140.0) * (0.5 + 0.5 * sin(d.x * 9.0 + d.z * 7.0));
    float3 col = lerp(float3(0.45, 0.62, 0.95), float3(0.95, 0.80, 0.62), core * 0.65);
    return col * (band * dust * (0.011 + 0.020 * core) * _GalaxyIntensity);
}
#endif

// ----------------------------------------------------------------------------
// Physical Double Rainbow (Primary 41.1 deg + Secondary 52.2 deg, 0 texture taps)
// ----------------------------------------------------------------------------
float3 CS25DBowSpectrum(float t)
{
    return lerp(float3(0.15, 0.02, 0.55), float3(0.02, 0.32, 1.0), smoothstep(0.0, 0.20, t))
           * (1.0 - smoothstep(0.22, 0.44, t))
         + lerp(float3(0.02, 0.80, 0.09), float3(1.0, 0.60, 0.025), smoothstep(0.47, 0.78, t))
           * smoothstep(0.20, 0.45, t) * (1.0 - smoothstep(0.78, 1.0, t))
         + float3(1.0, 0.10, 0.025) * smoothstep(0.65, 0.98, t);
}

float3 CS25DBowBand(float angle, float center, float span, float signDir, float footprint)
{
    span = max(span, 1e-4);
    float band = (angle - center) / span * signDir + 0.5;
    float aa = clamp(footprint / span, 0.03, 0.48);
    float edge = smoothstep(-aa, 0.17 + aa, band) * (1.0 - smoothstep(0.83 - aa, 1.0 + aa, band));
    return CS25DBowSpectrum(saturate(band)) * (edge * min(1.0, span / max(footprint, 1e-5)));
}

float3 CS25DRainbowOptics(float3 viewDir, float3 sunDir, float3 sunColor, float heightKm, float rayFootprint)
{
    if (_RainbowEnabled < 0.5 || sunDir.y <= 0.002 || viewDir.y <= -0.005)
        return 0.0;
    if (_RainbowIntensity <= 0.001 && _SecondaryRainbowIntensity <= 0.001)
        return 0.0;

    float3 axis = -sunDir;
    float4 pose = _RainbowPose;
    float arcMask = 1.0;

    if (abs(pose.x) > 0.001 || abs(pose.y) > 0.001 || pose.w < 359.5)
    {
        float az = atan2(axis.x, axis.z) + radians(pose.x);
        float el = clamp(asin(clamp(axis.y, -1.0, 1.0)) + radians(pose.y), radians(-89.5), radians(89.5));
        float sAz, cAz, sEl, cEl;
        sincos(az, sAz, cAz);
        sincos(el, sEl, cEl);
        axis = float3(sAz * cEl, sEl, cAz * cEl);
        if (pose.w < 359.5)
        {
            float3 r = float3(cAz, 0.0, -sAz);
            float3 u = cross(axis, r);
            float sRot, cRot;
            sincos(radians(pose.z), sRot, cRot);
            float2 rad = float2(dot(viewDir, r), dot(viewDir, u));
            float facing = dot(rad, float2(sRot, cRot)) / max(length(rad), 1e-4);
            float halfArc = radians(0.5 * clamp(pose.w, 10.0, 360.0));
            arcMask = smoothstep(cos(halfArc), cos(max(0.0, halfArc - radians(6.0))), facing);
        }
    }

    float angle = acos(clamp(dot(viewDir, axis), -1.0, 1.0));
    float wScale = clamp(_RainbowWidth, 0.35, 2.5);
    float3 bows = 0.0;
    if (_RainbowIntensity > 0.001)
        bows += _RainbowIntensity * CS25DBowBand(angle, radians(41.1), radians(2.2) * wScale, 1.0, rayFootprint);
    if (_SecondaryRainbowIntensity > 0.001)
        bows += _SecondaryRainbowIntensity * CS25DBowBand(angle, radians(52.2), radians(3.5) * wScale, -1.0, rayFootprint);

    float sunWindow = smoothstep(0.002, 0.045, sunDir.y);
    float horizFade = smoothstep(-0.005, 0.040, viewDir.y);
    return bows * sunColor * CS25DSunTransmittance(heightKm, sunDir.y) * (arcMask * sunWindow * horizFade * 0.11);
}

#endif
