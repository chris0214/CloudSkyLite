#ifndef CLOUDSKY25D_AURORA_INCLUDED
#define CLOUDSKY25D_AURORA_INCLUDED

// ============================================================================
// CloudSky 2.5D - Lightweight Multi-Curtain Procedural Aurora (0 textures!)
//   - Coherent sinuous geomagnetic curtain ribbons + vertical ray filaments
//   - 3-band emission altitude gradient (Lower Green -> Mid Cyan -> Upper Violet/Red)
//   - Auto-fades by sky luminance + strict opaque-cloud early-out in main frag()
//   - Default 36 samples (halved automatically in VRChat mirrors)
// ============================================================================

#if defined(_CLOUDSKY25D_AURORA)

float _AuroraEnabled;
float _AuroraIntensity;
float _AuroraHeading;
float _AuroraDistance;
float _AuroraBase;
float _AuroraHeight;
float _AuroraWidth;
float _AuroraScale;
float _AuroraCurl;
float _AuroraDetail;
float _AuroraSpeed;
float _AuroraSamples;
float _AuroraLayers;
float _AuroraColorLayers;
float _AuroraGlow;
float _AuroraSeed;
float4 _AuroraLowerColor;
float4 _AuroraMiddleColor;
float4 _AuroraUpperColor;

// Fast sine-free 2D value noise (zero uint ops -> instant D3D11 fxc compile)
float CS25DAuroraHash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float CS25DAuroraNoise(float2 p)
{
    float2 cell = floor(p);
    float2 f = p - cell;
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = CS25DAuroraHash(cell);
    float b = CS25DAuroraHash(cell + float2(1.0, 0.0));
    float c = CS25DAuroraHash(cell + float2(0.0, 1.0));
    float d = CS25DAuroraHash(cell + 1.0);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float2 CS25DAuroraArc(float u, float t, float seed, float layer)
{
    float a = u * 1.55 + seed + t * 0.055 + layer * 0.85;
    float b = u * 3.60 - seed * 0.70 - t * 0.095 + layer * 1.75;
    float f = u * 18.0 + 0.65 * sin(u * 4.8 - t * 0.42) - t * 0.85;
    float df = 18.0 + 3.12 * cos(u * 4.8 - t * 0.42);
    float2 broad = float2(0.22 * sin(a) + 0.09 * sin(b),
                          0.341 * cos(a) + 0.324 * cos(b));
    float2 fold = 0.015 * float2(sin(f), cos(f) * df);
    return float2(0.065 * u * u, 0.13 * u) + saturate(_AuroraCurl) * (broad + saturate(_AuroraDetail) * fold);
}

float CS25DAuroraSphereExit(float3 origin, float3 direction, float radius)
{
    float b = dot(origin, direction);
    float r = length(origin);
    return max(0.0, -b + sqrt(max(b * b - (r - radius) * (r + radius), 0.0)));
}

float3 CS25DEvaluateAurora(float heightKm, float3 direction, float rayFootprint, float timeSec, float jitter)
{
    if (_AuroraEnabled < 0.5 || _AuroraIntensity <= 0.001 || direction.y <= 0.005)
        return 0.0;

    float radius = CS25D_PLANET_RADIUS_KM;
    float3 origin = float3(0.0, radius + clamp(heightKm, 0.001, 20.0), 0.0);
    float baseKm = max(_AuroraBase * 0.001, 85.0);
    float thickKm = max(_AuroraHeight * 0.001, 30.0);
    float startKm = CS25DAuroraSphereExit(origin, direction, radius + baseKm);
    float endKm = CS25DAuroraSphereExit(origin, direction, radius + baseKm + thickKm);
    if (endKm <= startKm + 0.5)
        return 0.0;

    int maxCap = (_VRChatMirrorMode > 0.5) ? 24 : 64;
    int samples = (int)clamp(round(_AuroraSamples), 16.0, (float)maxCap);
    int layers = (int)clamp(round(_AuroraLayers), 1.0, 3.0);
    float stepKm = (endKm - startKm) / (float)samples;

    float heading = _AuroraHeading * (CS25D_PI / 180.0);
    float sH, cH;
    sincos(heading, sH, cH);
    float2 forward = float2(sH, cH);
    float2 side = float2(cH, -sH);
    float2 rayPlane = float2(dot(direction.xz, side), dot(direction.xz, forward));

    float scale = max(_AuroraScale * 0.001, 30.0);
    float width = max(_AuroraWidth * 0.001, 1.0);
    float distCenterKm = _AuroraDistance * 0.001;
    float t = timeSec * max(_AuroraSpeed, 0.0) * 0.14;
    float seed = _AuroraSeed * 0.371;

    // Atmospheric extinction along the ray up through the atmosphere once per pixel
    float3 trans = CS25DSunTransmittance(heightKm, max(direction.y, 0.01));
    float3 sum = 0.0;

    [loop]
    for (int i = 0; i < 64; ++i)
    {
        if (i >= samples)
            break;

        float distKm = startKm + ((float)i + jitter) * stepKm;
        float3 loc = origin + direction * distKm;
        float alt = length(loc) - radius;
        float2 plane = float2(dot(loc.xz, side), dot(loc.xz, forward));
        float2 centered = plane - float2(0.0, distCenterKm);
        float area = dot(centered, centered) / (460.0 * 460.0);
        float boundary = exp(-area * area);
        if (boundary < 1e-4)
            continue;

        float pixelKm = rayFootprint * distKm;
        float3 emitStep = 0.0;

        [loop]
        for (int layer = 0; layer < 3; ++layer)
        {
            if (layer >= layers)
                break;
            float layerWeight = (layer == 0) ? 1.0 : (0.58 * pow(0.65, (float)(layer - 1)));
            float z = alt - baseKm - (float)layer * thickKm * 0.04;
            float h = z / thickKm;
            if (h <= 0.0 || h >= 1.0)
                continue;

            float u = plane.x / scale;
            float2 arc = CS25DAuroraArc(u, t, seed + (float)layer * 1.17, (float)layer);
            float layerOffset = ((float)layer - (layers - 1.0) * 0.5) * 42.0;
            float path = distCenterKm + layerOffset + scale * arc.x;
            float slope = arc.y;
            float invNorm = rsqrt(1.0 + slope * slope);
            float offset = (plane.y - path) * invNorm;
            float segCross = abs(rayPlane.y - slope * rayPlane.x) * stepKm * invNorm;
            float curW = width * (1.35 + 1.15 * h);
            float filterVar = (pixelKm * pixelKm + segCross * segCross) / 12.0;
            float varCore = curW * curW + filterVar;
            float core = exp(-0.5 * offset * offset / varCore) * curW * rsqrt(varCore);
            float haloW = curW * 4.5;
            float varHalo = haloW * haloW + filterVar;
            float halo = exp(-0.5 * offset * offset / varHalo) * haloW * rsqrt(varHalo);
            if (max(core, halo * _AuroraGlow) < 1e-4)
                continue;

            // Vertical field-aligned shimmer rays
            float stripePhase = u * 72.0 + 2.6 * sin(u * 4.5 + seed) - t * 1.8;
            float stripeFoot = sqrt(pixelKm * pixelKm + abs(rayPlane.x * stepKm) * abs(rayPlane.x * stepKm)) * (72.0 / scale);
            float resolved = 1.0 - smoothstep(0.45, 2.2, stripeFoot);
            float rawStripe = pow(0.5 + 0.5 * sin(stripePhase), 3.0);
            float group = CS25DAuroraNoise(float2(u * 6.5 - t * 0.25, seed + (float)layer * 3.1));
            float rays = lerp(0.32, rawStripe, resolved);
            rays = lerp(0.58, 0.22 + rays * (0.65 + 0.85 * group), saturate(_AuroraDetail));

            // Smooth breathing & altitude emission envelope (delicate luminous lower rim + silky fading upper curtain tail)
            float breath = 0.72 + 0.28 * sin(t * 1.15 + u * 2.1 + (float)layer * 1.9);
            float env = smoothstep(0.0, 0.08, h) * (1.0 - smoothstep(0.72, 1.0, h));
            float lowerRim = 0.42 * exp(-0.5 * pow((h - 0.10) / 0.055, 2.0));
            float upperTail = exp(-2.5 * max(h - 0.10, 0.0));
            float energy = core * (lowerRim + (0.20 + 0.80 * rays) * upperTail)
                         + halo * saturate(_AuroraGlow) * 0.045 * exp(-0.5 * pow((h - 0.26) / 0.24, 2.0));

            float3 col = lerp(max(_AuroraLowerColor.rgb, 0.0), max(_AuroraMiddleColor.rgb, 0.0),
                              smoothstep(0.08, 0.38, h) * saturate(_AuroraColorLayers));
            col = lerp(col, max(_AuroraUpperColor.rgb, 0.0), smoothstep(0.36, 0.82, h));

            emitStep += col * (energy * env * breath * layerWeight);
        }

        sum += emitStep * boundary * (stepKm / 62.0);
    }

    return max(sum * trans * _AuroraIntensity, 0.0);
}
#endif

#endif
