Shader "CloudSkyLite/BIRP/Ground Cloud Shadow Cookie"
{
    Properties
    {
        [NoScaleOffset] _Cloud25DFormTex ("2D Cloud Formation (RGBA)", 2D) = "black" {}
        _CloudCoverage ("Cloud Coverage (0..10)", Range(0, 10)) = 3.8
        _CloudScale ("Cloud Macro Scale (m)", Float) = 12000
        _EvolutionSpeed ("Cloud Morph Speed", Range(0, 3)) = 0.65
        _Wind ("Wind Dir XZ, Speed (m/s), Reserved", Vector) = (0.8, 0.6, 16, 0)
        _CloudTime ("Time Override (-1 uses _Time.y)", Float) = -1
        _CloudSeedOffset ("Cloud Layout Offset XZ", Vector) = (0, 0, 0, 0)

        [Header(Ground Cloud Shadow Cookie)]
        _ShadowStrength ("Ground Cloud Shadow Strength", Range(0, 0.90)) = 0.58
        _ShadowSoftness ("Shadow Edge Softness", Range(0.03, 0.50)) = 0.18
        _ShadowTileScale ("Shadow Pattern Repeat Scale", Range(0.25, 4.0)) = 1.0
        _SunShadowFade ("Daylight Fade (1=Day, 0=Night)", Range(0, 1)) = 1.0
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _Cloud25DFormTex;
    float _CloudCoverage;
    float _CloudScale;
    float _EvolutionSpeed;
    float4 _Wind;
    float _CloudTime;
    float4 _CloudSeedOffset;

    float _ShadowStrength;
    float _ShadowSoftness;
    float _ShadowTileScale;
    float _SunShadowFade;

    float4 EvaluateGroundCloudShadowCookie(float2 uvCoord)
    {
        float strength = saturate(_ShadowStrength) * saturate(_SunShadowFade);
        if (strength <= 0.001 || _CloudCoverage <= 0.01)
            return float4(1.0, 1.0, 1.0, 1.0);

        float t = (_CloudTime < 0.0) ? _Time.y : _CloudTime;
        float lenSq = dot(_Wind.xy, _Wind.xy);
        float2 windDir = (lenSq > 1e-5) ? (_Wind.xy * rsqrt(lenSq)) : float2(0.8, 0.6);
        float scaleM = max(_CloudScale, 1500.0);

        // Strictly integer-periodic tiling across [0..1] guarantees 0 seam on Directional Light Cookie wrap
        float tileCount = max(round(clamp(_ShadowTileScale, 1.0, 4.0)), 1.0);
        float2 windUv = (windDir * (_Wind.z * t) + _CloudSeedOffset.xz) / scaleM;
        float2 uv = uvCoord * tileCount + windUv;

        float4 formSample = tex2D(_Cloud25DFormTex, uv);
        float evoBlend = (0.5 - 0.5 * cos(t * max(_EvolutionSpeed, 0.0) * 0.018)) * 0.42;
        float formR = lerp(formSample.r, formSample.a, evoBlend);

        // Match main sky shader V11 0..10 coverage curve, accounting for 3D cauliflower rim carving (+0.21)
        // so fair-weather cumulus yields crisp dappled sunlit clearings & drifting shadows on the ground
        float cov03 = clamp(_CloudCoverage, 0.0, 10.0) * 0.3;
        float zeroPush = (cov03 < 0.2) ? (0.2 * (1.0 - cov03 / 0.2)) : 0.0;
        float internalDensity = clamp((cov03 - zeroPush) * 1.15, -0.20, 3.00);
        float oneMinusD = max(1.0 - internalDensity / 6.5, 0.0);
        float overcastLerp = saturate((cov03 - 1.98) / 0.40);
        float threshold = oneMinusD * oneMinusD * oneMinusD - 0.25 + lerp(0.21, 0.04, overcastLerp);

        float soft = max(_ShadowSoftness, 0.03);
        float cloudCore = smoothstep(threshold - soft * 0.35, threshold + soft, formR);
        // Modulate shadow depth gently by cumulus column height (G channel) for natural volumetric thickness variation
        float heightWeight = lerp(0.68, 1.08, saturate((formSample.g - 0.72) * 3.6));
        float cloudMask = saturate(cloudCore * lerp(heightWeight, 1.0, overcastLerp));

        float overcastDamp = lerp(1.0, 0.72, overcastLerp);
        float sunTransmission = 1.0 - cloudMask * strength * overcastDamp;
        sunTransmission = clamp(sunTransmission, 0.14, 1.0);

        // Unity BIRP Directional Light Cookie reads Alpha (RGB mirrors Alpha for clean Inspector preview)
        return float4(sunTransmission, sunTransmission, sunTransmission, sunTransmission);
    }
    ENDCG

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        // Pass 0: Unity CustomRenderTexture realtime GPU self-update pass (0 runtime C# scripts in VRChat!)
        Pass
        {
            Name "UpdateGroundCloudCookie"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment fragCRT
            #include "UnityCustomRenderTexture.cginc"

            float4 fragCRT(v2f_customrendertexture IN) : SV_Target
            {
                return EvaluateGroundCloudShadowCookie(IN.globalTexcoord.xy);
            }
            ENDCG
        }

        // Pass 1: Synchronous Graphics.Blit pass for immediate EditMode / Batchmode preview updates
        Pass
        {
            Name "BlitGroundCloudCookie"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertBlit
            #pragma fragment fragBlit

            struct v2fBlit
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
            };

            v2fBlit vertBlit(appdata_img v)
            {
                v2fBlit o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            float4 fragBlit(v2fBlit i) : SV_Target
            {
                return EvaluateGroundCloudShadowCookie(i.uv);
            }
            ENDCG
        }
    }
    Fallback Off
}
