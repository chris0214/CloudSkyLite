Shader "Hidden/CloudSkyLite/AtmosphereLUTBaker"
{
    Properties
    {
        _SpectralTransmittanceLUT ("Spectral Transmittance LUT", 2D) = "white" {}
        _SpectralMultiScatteringLUT ("Spectral Multi-Scattering LUT", 2D) = "black" {}
        _AirDensity ("Air Density", Float) = 1
        _AerosolDensity ("Aerosol Density", Float) = 1
        _OzoneDensity ("Ozone Density", Float) = 1
        _AtmosphereParams ("AerosolH SSA SolarOptics Reserved", Vector) = (0.80, 0.972, 1.0, 0.0)
        _GroundColor ("Ground Albedo", Color) = (0.12, 0.14, 0.16, 1)
        _ObserverHeightKm ("Observer Height Km", Float) = 0.2
        _Samples ("Integration Samples", Float) = 36
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        // Pass 0: 4-Band Spectral Transmittance LUT (256 x 128 RGBAHalf)
        Pass
        {
            Name "SpectralTransmittance"
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Includes/CloudSkyLiteAtmosphere.cginc"

            float4 frag(v2f_img i) : SV_Target
            {
                float2 pixel = min(floor(saturate(i.uv) * float2(256.0, 128.0)), float2(255.0, 127.0));
                float2 unitUv = pixel / float2(255.0, 127.0);
                float rho = CS25D_HORIZON_DIST_MAX * unitUv.y;
                float radius = sqrt(CS25D_PLANET_RADIUS_KM * CS25D_PLANET_RADIUS_KM + rho * rho);
                float heightKm = clamp(radius - CS25D_PLANET_RADIUS_KM, 0.0, CS25D_TOP_RADIUS_KM - CS25D_PLANET_RADIUS_KM);
                float dMin = CS25D_TOP_RADIUS_KM - radius;
                float dMax = rho + CS25D_HORIZON_DIST_MAX;
                float d = dMin + unitUv.x * (dMax - dMin);
                float cosine = (d <= 1e-6) ? 1.0 : clamp((CS25D_HORIZON_DIST_SQ - rho * rho - d * d) / (2.0 * radius * d), -1.0, 1.0);

                float3 origin = float3(0.0, CS25D_PLANET_RADIUS_KM + max(heightKm, 0.001), 0.0);
                float horiz = sqrt(max((1.0 - cosine) * (1.0 + cosine), 1e-8));
                float3 dir = normalize(float3(horiz, cosine, 0.0));
                float distKm = CS25DSpectralRayExit(origin, dir);

                float4 od = 0.0;
                const int kSteps = 64;
                [loop]
                for (int s = 0; s < kSteps; ++s)
                {
                    float t0 = (float)s / (float)kSteps;
                    float t1 = (float)(s + 1) / (float)kSteps;
                    float s0 = t0 * t0 * distKm;
                    float s1 = t1 * t1 * distKm;
                    float3 pos = origin + dir * (0.5 * (s0 + s1));
                    float4 mol, aero, ext;
                    CS25DSpectralMedium(length(pos) - CS25D_PLANET_RADIUS_KM, mol, aero, ext);
                    od += ext * (s1 - s0);
                }
                return exp(-od);
            }
            ENDCG
        }

        // Pass 1: 4-Band Spectral Infinite-Order Multi-Scattering LUT (64 x 64 RGBAHalf)
        Pass
        {
            Name "SpectralMultiScattering"
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Includes/CloudSkyLiteAtmosphere.cginc"

            float4 frag(v2f_img i) : SV_Target
            {
                float2 pixel = min(floor(saturate(i.uv) * float2(64.0, 64.0)), float2(63.0, 63.0));
                float2 uv = pixel / float2(63.0, 63.0);
                float s = clamp(2.0 * uv.x - 1.0, -1.0, 1.0);
                float absS = abs(s);
                float mu = (absS * absS + 0.35 * absS) / 1.35;
                float sunCos = clamp(s >= 0.0 ? mu : -mu, -1.0, 1.0);
                float heightKm = clamp(uv.y * uv.y * 100.0, 0.001, 99.999);

                float3 origin = float3(0.0, CS25D_PLANET_RADIUS_KM + heightKm, 0.0);
                float sinSun = sqrt(max(1.0 - sunCos * sunCos, 0.0));
                float3 sunDir = float3(sinSun, sunCos, 0.0);
                float4 groundAlbedo = CS25DSpectralRGBTo4Band(_GroundColor.rgb);

                float4 meanLum = 0.0;
                float4 meanFms = 0.0;
                const float goldenAngle = 2.39996322972865332;
                const float isoPhase = 1.0 / (4.0 * CS25D_PI);
                const int dirCount = 64;
                const int stepCount = 24;

                [loop]
                for (int dIdx = 0; dIdx < dirCount; ++dIdx)
                {
                    float y = 1.0 - 2.0 * ((float)dIdx + 0.5) / (float)dirCount;
                    float rad = sqrt(max(1.0 - y * y, 0.0));
                    float phi = (float)dIdx * goldenAngle;
                    float3 dir = float3(rad * cos(phi), y, rad * sin(phi));

                    float rayLen = CS25DSpectralRayExit(origin, dir);
                    float groundDist;
                    bool hitsGround = CS25DSpectralGroundDistance(origin, dir, groundDist);
                    if (hitsGround)
                        rayLen = min(rayLen, groundDist);

                    float stepLen = rayLen / (float)stepCount;
                    float4 vTrans = 1.0;
                    float4 lum = 0.0;
                    float4 fms = 0.0;

                    [loop]
                    for (int st = 0; st < stepCount; ++st)
                    {
                        float3 pos = origin + dir * (((float)st + 0.5) * stepLen);
                        float r = length(pos);
                        float h = max(r - CS25D_PLANET_RADIUS_KM, 0.0);
                        float localSunMu = dot(pos / r, sunDir);
                        float4 mol, aero, ext;
                        CS25DSpectralMedium(h, mol, aero, ext);
                        float4 scat = mol + aero;
                        float4 sunT = CS25DSpectralLookupSolarTransmittance(h, localSunMu);
                        float4 tau = ext * stepLen;
                        float4 scatInt = scat * stepLen * CS25DSpectralIntegralFactor(tau);
                        fms += vTrans * scatInt;
                        lum += vTrans * scatInt * sunT * isoPhase;
                        vTrans *= exp(-tau);
                    }

                    if (hitsGround)
                    {
                        float3 n = normalize(origin + dir * rayLen);
                        float gSunMu = dot(n, sunDir);
                        float4 gDirect = CS25DSpectralLookupSolarTransmittance(0.001, gSunMu) * (max(gSunMu, 0.0) / CS25D_PI);
                        lum += vTrans * groundAlbedo * gDirect;
                        fms += vTrans * groundAlbedo;
                    }

                    meanLum += lum * (1.0 / (float)dirCount);
                    meanFms += fms * (1.0 / (float)dirCount);
                }

                return max(meanLum / max(1.0 - meanFms, 0.02), 0.0);
            }
            ENDCG
        }

        // Pass 2: 24-Hour Non-Linear Sun-Elevation Sky Atlas (128 x 1536 RGBAHalf = 24 slices of 128 x 64)
        Pass
        {
            Name "Sky24hAtlas"
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Includes/CloudSkyLiteAtmosphere.cginc"

            float _ObserverHeightKm;
            float _Samples;

            float4 frag(v2f_img i) : SV_Target
            {
                const float width = 128.0;
                const float totalHeight = CS25D_ATLAS_SLICES * CS25D_ATLAS_SLICE_H; // 1536
                float2 pixel = floor(saturate(i.uv) * float2(width, totalHeight));
                pixel = min(pixel, float2(width - 1.0, totalHeight - 1.0));

                float sliceIdx = floor(pixel.y / CS25D_ATLAS_SLICE_H);
                float localY = pixel.y - sliceIdx * CS25D_ATLAS_SLICE_H;

                float sunY = CS25DAtlasUToSunY(sliceIdx / (CS25D_ATLAS_SLICES - 1.0));
                float sunZ = sqrt(max(1.0 - sunY * sunY, 0.0));
                float3 sunDir = normalize(float3(0.0, sunY, sunZ));

                float heightKm = clamp(_ObserverHeightKm, 0.001, 20.0);
                float radius = CS25D_PLANET_RADIUS_KM + heightKm;
                float horizonMu = -sqrt(heightKm * (2.0 * CS25D_PLANET_RADIUS_KM + heightKm)) / radius;
                float horizonZenith = acos(horizonMu);

                bool ground = localY >= CS25D_ATLAS_SKY_ROWS;
                float groundRows = CS25D_ATLAS_SLICE_H - CS25D_ATLAS_SKY_ROWS;
                float coord = ground
                    ? ((localY - CS25D_ATLAS_SKY_ROWS) / max(groundRows - 1.0, 1.0))
                    : (localY / max(CS25D_ATLAS_SKY_ROWS - 1.0, 1.0));

                float zenith = ground
                    ? (horizonZenith + 1e-5 + (CS25D_PI - horizonZenith - 1e-5) * coord * coord)
                    : ((horizonZenith - 1e-5) * (1.0 - (1.0 - coord) * (1.0 - coord)));

                float azimuth = CS25D_PI * pixel.x / (width - 1.0);
                float sinZ = sin(zenith);
                float3 dir = float3(sin(azimuth) * sinZ, cos(zenith), cos(azimuth) * sinZ);

                float3 radiance = CS25DSpectralEvaluateAtmosphere(dir, sunDir, heightKm, (int)_Samples, _GroundColor.rgb);
                return float4(radiance, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
