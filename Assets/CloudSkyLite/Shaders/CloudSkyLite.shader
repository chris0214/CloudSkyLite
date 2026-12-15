Shader "CloudSkyLite/BIRP/Physical 2.5D Sky"
{
    Properties
    {
        [Header(24h Day Night Cycle)]
        [Enum(ManualSunDirection,0,FollowSceneSunLight,1,BuiltIn24hClock,2)] _SunControlMode ("Sun Control Mode", Float) = 1
        _TimeOfDay ("Time Of Day (0..24h)", Range(0, 24)) = 15.5
        _AutoCycleSpeed ("Auto 24h Cycle Speed (hrs/min)", Range(0, 24)) = 0
        _SunLatitudeTilt ("Sun Orbit Tilt (deg)", Range(0, 75)) = 28
        _SunAzimuthOffset ("Sun Orbit Azimuth (deg)", Range(0, 360)) = 0
        _SunDirection ("Manual Sun Direction", Vector) = (0.45, 0.42, 0.78, 0)
        [HDR] _SunColor ("Sun Color", Color) = (1, 0.98, 0.94, 1)
        _SunIntensity ("Solar Intensity", Range(0, 40)) = 14
        _SunAngularRadius ("Sun Angular Radius (deg)", Range(0.1, 2.0)) = 0.27

        [Header(Physical Spectral Atmosphere)]
        [NoScaleOffset] _Sky24hAtlasTex ("Baked 24h Spectral Sky Atlas", 2D) = "black" {}
        [NoScaleOffset] _SpectralTransmittanceLUT ("Spectral Transmittance LUT", 2D) = "white" {}
        [NoScaleOffset] _SpectralMultiScatteringLUT ("Spectral Multi-Scattering LUT", 2D) = "black" {}
        _AirDensity ("Air Density", Range(0, 4)) = 1
        _AerosolDensity ("Aerosol Density", Range(0, 4)) = 1
        _OzoneDensity ("Ozone Density", Range(0, 4)) = 1
        _AtmosphereParams ("AerosolH SSA SolarOptics Reserved", Vector) = (0.80, 0.972, 1.0, 0.0)
        _AtmosphereAltitude ("Observer Altitude (m)", Float) = 200
        _GroundColor ("Ground Albedo", Color) = (0.12, 0.14, 0.16, 1)
        _Exposure ("Exposure", Range(0.1, 4)) = 0.78
        _TwilightAutoExposure ("Twilight Auto Exposure", Range(0, 1)) = 0.82
        _TwilightBlueClarity ("Twilight Blue Clarity", Range(0, 1)) = 0.55
        [Toggle(_CLOUDSKY25D_TONEMAP)] _ToneMap ("Apply ACES Tone Mapping", Float) = 1

        [Header(Main Clouds 25D Scheme A)]
        [NoScaleOffset] _Cloud25DFormTex ("2D Cloud Formation (RGBA)", 2D) = "black" {}
        [NoScaleOffset] _Cloud25DDetailTex ("2D Cloud Detail (RGBA)", 2D) = "gray" {}
        [NoScaleOffset] _Cloud25DProfileTex ("2D Cloud Height Profile LUT", 2D) = "white" {}
        _CloudCoverage ("Cloud Coverage (0 Clear .. 10 Overcast)", Range(0, 10)) = 3.8
        [ToggleUI] _CloudSkyExplicitPrecip ("Use Explicit Rain and Snow", Float) = 0
        _CloudSkyRain ("Rain Intensity", Range(0, 1)) = 0
        _CloudSkySnow ("Snow Intensity", Range(0, 1)) = 0
        _CloudBase ("Cloud Base Altitude (m)", Range(350, 6000)) = 680
        _CloudThickness ("Cloud Thickness (m)", Range(300, 3500)) = 1080
        _CloudScale ("Cloud Macro Scale (m)", Range(3000, 40000)) = 12000
        _DetailScale ("Cloud Detail Scale (m)", Range(400, 6000)) = 1180
        _DetailStrength ("Cauliflower Detail Carving", Range(0, 2.0)) = 1.22
        _DetailVerticalShift ("2.5D Vertical Detail Parallax", Range(0, 2.0)) = 0.65
        _ErosionPower ("Detail Erosion Power", Range(1.0, 4.0)) = 3.0
        _CloudExtinction ("Cloud Optical Density", Range(0.2, 6.0)) = 1.85
        _SoftRimWidth ("Soft Feathery Rim Width", Range(0, 1)) = 0.20
        _BackdropTranslucency ("Rim Sky Translucency", Range(0, 1.5)) = 0.55
        _SkyBlueShadowTint ("Sky-Blue Shadow Tint", Range(0, 1)) = 0.34
        _BillowPlumpness ("Billow Plumpness", Range(0, 1)) = 0.12
        _HeightShear ("Wind Height Shear", Range(0, 0.5)) = 0.16
        _EvolutionSpeed ("Cloud Morph Speed", Range(0, 3)) = 0.65
        _Wind ("Wind Dir XZ, Speed (m/s), Reserved", Vector) = (0.8, 0.6, 16, 0)
        _CloudTime ("Time Override (-1 uses _Time.y)", Float) = -1
        _CloudSeedOffset ("Cloud Layout Offset XZ", Vector) = (0, 0, 0, 0)

        [Header(Local Cloud Paint Manual Control)]
        [Toggle(_CLOUDSKY25D_CLOUD_PAINT)] _UseCloudPaint ("Enable Local Cloud Paint", Float) = 0
        [NoScaleOffset] _Cloud25DPaintTex ("2D Cloud Paint Map (RGB)", 2D) = "black" {}
        [Enum(SkyDomeHorizon,0,WorldPlanarXZ,1)] _CloudPaintProjection ("Paint Mapping Mode", Float) = 0
        _CloudPaintParams ("Paint Center XZ, World Size (m), Opacity", Vector) = (0, 0, 110000, 1)
        _CloudPaintFeather ("Paint Natural Edge Breakup", Range(0, 1)) = 0.72
        [ToggleUI] _CloudPaintFollowWind ("Paint Map Drifts With Wind", Float) = 0

        [Header(Cloud Lighting And Quality)]
        _CloudTint ("Cloud Albedo Tint", Color) = (0.98, 0.99, 1.0, 1)
        _ForwardScattering ("Forward Silver-Lining", Range(0, 0.9)) = 0.72
        _BackwardScattering ("Backward Scattering", Range(0, 0.7)) = 0.22
        _MultipleScattering ("Multiple Scattering", Range(0, 0.9)) = 0.58
        _PhiFwdIntensity ("Internal Diffusion Glow", Range(0, 1.5)) = 0.62
        _AmbientIntensity ("Sky Ambient Intensity", Range(0, 3)) = 0.80
        _SunCloudIntensity ("Sun Cloud Illumination", Range(0, 4)) = 1.25
        _MoonCloudIntensity ("Moon Cloud Illumination", Range(0, 8)) = 1.65
        _StarCloudIntensity ("Star/Galaxy Cloud Ambient", Range(0, 4)) = 1.15
        _AerialPerspective ("Horizon Aerial Haze", Range(0, 3)) = 1.05
        [IntRange] _CloudSteps ("2.5D Shell Steps (16..24 Rec.)", Range(8, 32)) = 20
        _MaxCloudDistance ("Max Cloud Distance (m)", Range(15000, 90000)) = 50000
        _MirrorQuality ("VRChat Mirror Quality (0 hides)", Range(0, 1)) = 0.5

        [Header(High Clouds 2D Cirrus And Altocumulus)]
        [Toggle(_CLOUDSKY25D_HIGH_CLOUDS)] _HighClouds ("Enable 2D High Clouds", Float) = 1
        [NoScaleOffset] _HighCloud2DTex ("2D High Cloud Atlas (RGBA)", 2D) = "black" {}
        [Enum(Cirrus,0,Altocumulus,1,Blended,2)] _HighCloudStyle ("High Cloud Style", Float) = 0
        _HighCloudCoverage ("High Cloud Coverage", Range(0, 1)) = 0.38
        _HighCloudOpacity ("High Cloud Opacity", Range(0, 1)) = 0.28
        _HighCloudAltitude ("High Cloud Altitude (m)", Range(5000, 14000)) = 8200
        _HighCloudScale ("High Cloud Scale (m)", Range(6000, 60000)) = 22000
        _HighCloudRotation ("High Cloud Heading (deg)", Range(0, 360)) = 25
        _HighCloudWindSpeed ("High Cloud Wind Speed (m/s)", Range(0, 80)) = 28
        _HighCloudLightResponse ("High Cloud Sunset Response", Range(0, 2)) = 1.0
        _HighCloudHorizonFade ("High Cloud Horizon Fade", Range(0, 1)) = 0.35
        [HDR] _HighCloudTint ("High Cloud Tint", Color) = (1, 1, 1, 1)

        [Header(Moon And Night Sky)]
        [ToggleUI] _MoonEnabled ("Enable Moon", Float) = 1
        [ToggleUI] _AutoOppositeMoon ("Auto-Orbit Moon Opposite Sun", Float) = 1
        [NoScaleOffset] _MoonAlbedoTex ("Moon Albedo (Optional)", 2D) = "white" {}
        _MoonDirection ("Manual Moon Direction", Vector) = (-0.45, 0.50, -0.74, 0)
        [HDR] _MoonColor ("Moon Color", Color) = (0.86, 0.92, 1.0, 1)
        _MoonIntensity ("Moon Sky Illumination", Range(0, 2)) = 0.068
        _MoonDiskIntensity ("Moon Disk Brightness", Range(0, 40)) = 10
        _MoonAngularRadius ("Moon Angular Radius (deg)", Range(0.1, 4.0)) = 0.65
        _MoonRotation ("Moon Surface Rotation (deg)", Range(0, 360)) = 0
        _LunarCoronaStrength ("Lunar Corona Glow", Range(0, 2)) = 0.65
        _AirglowIntensity ("Night Airglow", Range(0, 0.02)) = 0.002
        [HDR] _AirglowColor ("Night Airglow Color", Color) = (0.22, 0.42, 0.44, 1)

        [Header(Stars And Milky Way)]
        [Toggle(_CLOUDSKY25D_STARS)] _StarFeature ("Compile Stars & Milky Way", Float) = 1
        [ToggleUI] _StarsEnabled ("Show Stars", Float) = 1
        [Enum(Procedural,0,RealHYGCatalog,1)] _StarSource ("Star Source", Float) = 0
        [NoScaleOffset] _RealStarData ("HYG Star Data (Optional)", 2D) = "black" {}
        _StarIntensity ("Star Brightness", Range(0, 4)) = 1.15
        _StarDensity ("Procedural Star Density", Range(0, 2)) = 1.0
        _StarSize ("Star Size (deg)", Range(0.008, 0.08)) = 0.024
        _StarScintillation ("Star Twinkle", Range(0, 0.6)) = 0.18
        _StarSeed ("Star Seed", Float) = 731
        _StarLimitMagnitude ("HYG Faintest Magnitude", Range(1, 7.5)) = 6.5
        _StarRotation ("Celestial Rotation XYZ (deg)", Vector) = (0, 0, 0, 0)
        [ToggleUI] _StarsAutoVisibility ("Auto Fade In Daylight", Float) = 1
        [ToggleUI] _GalaxyEnabled ("Show Milky Way", Float) = 1
        [NoScaleOffset] _ObservedGalaxyTex ("Milky Way Panorama (Optional)", 2D) = "black" {}
        _GalaxyIntensity ("Milky Way Brightness", Range(0, 4)) = 1.0
        _GalaxySaturation ("Milky Way Saturation", Range(0, 2)) = 0.85
        _GalaxyContrast ("Milky Way Contrast", Range(0.5, 2)) = 1.05
        [HideInInspector] _WorldToEquatorial0 ("Equatorial X", Vector) = (0, 0, 1, 0)
        [HideInInspector] _WorldToEquatorial1 ("Equatorial Y", Vector) = (1, 0, 0, 0)
        [HideInInspector] _WorldToEquatorial2 ("Equatorial Z", Vector) = (0, 1, 0, 0)

        [Header(Aurora Night Northern Lights)]
        [Toggle(_CLOUDSKY25D_AURORA)] _AuroraFeature ("Compile Aurora", Float) = 1
        [ToggleUI] _AuroraEnabled ("Enable Aurora", Float) = 0
        _AuroraIntensity ("Aurora Intensity", Range(0, 5)) = 0.55
        _AuroraHeading ("Aurora Compass Heading (deg)", Range(0, 360)) = 0
        _AuroraDistance ("Aurora Curtain Distance (m)", Float) = 195000
        _AuroraBase ("Aurora Base Altitude (m)", Float) = 105000
        _AuroraHeight ("Aurora Vertical Height (m)", Float) = 125000
        _AuroraWidth ("Aurora Curtain Thickness (m)", Float) = 2200
        _AuroraScale ("Aurora Fold Scale (m)", Float) = 150000
        _AuroraCurl ("Aurora Curtain Curl", Range(0, 1)) = 0.72
        _AuroraDetail ("Aurora Vertical Rays", Range(0, 1)) = 0.72
        _AuroraSpeed ("Aurora Motion Speed", Range(0, 2)) = 0.35
        [IntRange] _AuroraSamples ("Aurora Ray Steps (24..48 Rec.)", Range(16, 64)) = 36
        [IntRange] _AuroraLayers ("Aurora Curtain Layers", Range(1, 3)) = 2
        _AuroraColorLayers ("Aurora Mid-Color Blend", Range(0, 1)) = 0.55
        _AuroraGlow ("Aurora Soft Halo", Range(0, 1)) = 0.35
        _AuroraSeed ("Aurora Seed", Float) = 27
        [HDR] _AuroraLowerColor ("Aurora Lower Color", Color) = (0.12, 1.0, 0.42, 1)
        [HDR] _AuroraMiddleColor ("Aurora Middle Color", Color) = (0.08, 0.82, 0.75, 1)
        [HDR] _AuroraUpperColor ("Aurora Upper Color", Color) = (0.68, 0.16, 0.45, 1)

        [Header(Rainbow Daytime Optics)]
        [ToggleUI] _RainbowEnabled ("Enable Rainbow", Float) = 0
        _RainbowIntensity ("Primary Rainbow Intensity", Range(0, 2)) = 0.55
        _SecondaryRainbowIntensity ("Secondary Rainbow Intensity", Range(0, 1.5)) = 0.22
        _RainbowWidth ("Rainbow Band Width", Range(0.4, 2.0)) = 1.0
        _RainbowPose ("Rainbow Pose (Az El Roll Arc)", Vector) = (0, 0, 0, 360)
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _CLOUDSKY25D_TONEMAP
            #pragma shader_feature_local _ _CLOUDSKY25D_HIGH_CLOUDS
            #pragma shader_feature_local _ _CLOUDSKY25D_STARS
            #pragma shader_feature_local _ _CLOUDSKY25D_AURORA
            #pragma shader_feature_local _ _CLOUDSKY25D_CLOUD_PAINT

            #include "UnityCG.cginc"
            #include "Includes/CloudSkyLiteAtmosphere.cginc"
            #include "Includes/CloudSkyLiteClouds.cginc"
            #include "Includes/CloudSkyLiteCelestial.cginc"
            #include "Includes/CloudSkyLiteAurora.cginc"

            float _SunControlMode;
            float _TimeOfDay;
            float _AutoCycleSpeed;
            float _SunLatitudeTilt;
            float _SunAzimuthOffset;
            float4 _SunDirection;
            float4 _SunColor;
            float _SunIntensity;
            float _SunAngularRadius;
            float _Exposure;
            float _AirglowIntensity;
            float4 _AirglowColor;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 direction : TEXCOORD0;
                nointerpolation float3 sunDir : TEXCOORD1;
                nointerpolation float3 moonDir : TEXCOORD2;
                nointerpolation float3 ambientTop : TEXCOORD3;
                nointerpolation float3 ambientSunHorizon : TEXCOORD4;
                nointerpolation float3 ambientBottom : TEXCOORD5;
                nointerpolation float3 moonAmbientTop : TEXCOORD6;
                nointerpolation float3 moonAmbientSunHorizon : TEXCOORD7;
                nointerpolation float3 moonAmbientBottom : TEXCOORD8;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 CS25DResolveSunDirection()
            {
                if (_SunControlMode > 1.5)
                {
                    float tSec = CS25DCloudTime();
                    float hour = _TimeOfDay + ((_AutoCycleSpeed > 0.0) ? ((tSec / 60.0) * _AutoCycleSpeed) : 0.0);
                    float theta = (hour - 6.0) * (CS25D_PI / 12.0);
                    float tiltRad = radians(clamp(_SunLatitudeTilt, 0.0, 75.0));
                    float azRad = radians(_SunAzimuthOffset);
                    float3 localSun = float3(cos(theta), sin(theta) * cos(tiltRad), -sin(theta) * sin(tiltRad));
                    float sA, cA;
                    sincos(azRad, sA, cA);
                    return normalize(float3(localSun.x * cA - localSun.z * sA, localSun.y, localSun.x * sA + localSun.z * cA));
                }
                if (_SunControlMode > 0.5)
                {
                    float3 sceneLight = _WorldSpaceLightPos0.xyz;
                    if (dot(sceneLight, sceneLight) > 0.25)
                        return normalize(sceneLight);
                }
                return normalize(_SunDirection.xyz + float3(0.0, 1e-6, 0.0));
            }

            float CS25DIGN(float2 pixelCoord)
            {
                return lerp(0.04, 0.96, frac(52.9829189 * frac(dot(pixelCoord, float2(0.06711056, 0.00583715)))));
            }

            float3 CS25DToneMap(float3 value)
            {
                return saturate((value * (2.51 * value + 0.03)) / (value * (2.43 * value + 0.59) + 0.14));
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.direction = mul((float3x3)unity_ObjectToWorld, v.vertex.xyz);

                float3 sunDir = CS25DResolveSunDirection();
                float3 moonDir = CS25DResolveMoonDirection(sunDir);
                o.sunDir = sunDir;
                o.moonDir = moonDir;

                float heightKm = max(_AtmosphereAltitude * 0.001, 0.003);
                float3 sunEnergy = _SunColor.rgb * _SunIntensity;
                float3 sunHoriz, antiSunHoriz;
                CS25DGetHorizonSampleDirections(sunDir, sunHoriz, antiSunHoriz);

                o.ambientTop = CS25DSampleSky24h(float3(0.0, 1.0, 0.0), sunDir, heightKm, _GroundColor.rgb) * sunEnergy;
                o.ambientSunHorizon = CS25DSampleSky24h(sunHoriz, sunDir, heightKm, _GroundColor.rgb) * sunEnergy;
                o.ambientBottom = CS25DSampleSky24h(antiSunHoriz, sunDir, heightKm, _GroundColor.rgb) * sunEnergy;

                float starsOn = 0.0, starInt = 0.0, galOn = 0.0, galInt = 0.0;
            #if defined(_CLOUDSKY25D_STARS)
                starsOn = _StarsEnabled;
                starInt = _StarIntensity;
                galOn = _GalaxyEnabled;
                galInt = _GalaxyIntensity;
            #endif
                CS25DApplyCanopyAndStarAmbient(sunDir, sunEnergy, starsOn, starInt, galOn, galInt,
                    o.ambientTop, o.ambientSunHorizon, o.ambientBottom);

                o.moonAmbientTop = 0.0;
                o.moonAmbientSunHorizon = 0.0;
                o.moonAmbientBottom = 0.0;
                if (_MoonEnabled > 0.5 && moonDir.y > -0.05)
                {
                    // Delay lunar ambient takeover until after Civil-Twilight Blue Hour (-4.3 deg -> -7.8 deg)
                    float moonNightGate = 1.0 - smoothstep(-0.135, -0.075, sunDir.y);
                    float3 moonEnergy = _MoonColor.rgb * max(_MoonIntensity, 0.0) * moonNightGate;
                    if (any(moonEnergy > 0.0))
                    {
                        float3 mHoriz, antiMHoriz;
                        CS25DGetHorizonSampleDirections(moonDir, mHoriz, antiMHoriz);
                        o.moonAmbientTop = CS25DEvaluateLunarNightSky(float3(0.0, 1.0, 0.0), moonDir, heightKm) * moonEnergy;
                        o.moonAmbientSunHorizon = CS25DEvaluateLunarNightSky(mHoriz, moonDir, heightKm) * moonEnergy;
                        o.moonAmbientBottom = CS25DEvaluateLunarNightSky(antiMHoriz, moonDir, heightKm) * moonEnergy;
                    }
                }
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 direction = normalize(i.direction);
                float3 sunDir = i.sunDir;
                float3 moonDir = i.moonDir;
                float3 originWS = _WorldSpaceCameraPos;
                float heightKm = max(_AtmosphereAltitude * 0.001, 0.003);
                float3 sunColor = _SunColor.rgb * _SunIntensity;

                // Compute derivatives unconditionally at top level (zero fwidth/ddx/ddy in branches!)
                float rayFootprint = max(length(ddx(direction)), length(ddy(direction)));

            #if defined(USING_STEREO_MATRICES)
                // Zero-trig octahedral world-direction hash: identical across both VR eyes with zero atan2/asin cost
                float2 octDir = direction.xz / max(abs(direction.x) + abs(direction.y) + abs(direction.z), 1e-4);
                float2 stereoAngCoord = floor(octDir * 2048.0);
                float pixelJitter = CS25DIGN(stereoAngCoord);
            #else
                float pixelJitter = CS25DIGN(i.vertex.xy);
            #endif

                // 1. 24-Hour Physical Spectral Sky (2 x 2D lookups -> 0 raymarch steps!)
                float3 sky = CS25DSampleSky24h(direction, sunDir, heightKm, _GroundColor.rgb) * sunColor;

                // Physical Sun Disk (limb darkening + horizon flattening refraction)
                float3 celestialDisks = CS25DEvaluatePhysicalSolarDisk(direction, sunDir, sunColor,
                    _SunAngularRadius, heightKm, rayFootprint);

                // Moon Sky & Physical Moon Disk
                float3 moonColor = 0.0;
                if (_MoonEnabled > 0.5)
                {
                    float moonNightGate = 1.0 - smoothstep(-0.135, -0.075, sunDir.y);
                    moonColor = _MoonColor.rgb * max(_MoonIntensity, 0.0) * moonNightGate;
                    if (any(moonColor > 0.0) && moonDir.y > -0.05)
                    {
                        sky += CS25DEvaluateLunarNightSky(direction, moonDir, heightKm) * moonColor;
                    }
                    celestialDisks += CS25DMoonDisk(direction, moonDir, sunDir, heightKm, rayFootprint);
                }

                // Subtle night airglow (keeps moonless midnight sky rich deep indigo instead of crushed #000)
                float nightAirglowGate = (1.0 - smoothstep(-0.16, -0.04, sunDir.y)) * smoothstep(-0.02, 0.14, direction.y);
                float3 airglow = max(_AirglowColor.rgb, 0.0) * (_AirglowIntensity * nightAirglowGate * (1.0 + 1.8 * exp(-direction.y * 5.0)));
                sky += airglow;

                // 2. 2.5D Heightfield Main Clouds (Scheme A: coarse-to-fine 2D heightfield + 3-step bisection + 2-tap shadows)
                CS25DCloudResult clouds = CS25DTraceMainClouds(originWS, direction,
                    sunDir, sunColor, i.ambientTop, i.ambientSunHorizon, i.ambientBottom,
                    rayFootprint, pixelJitter,
                    moonDir, moonColor, i.moonAmbientTop, i.moonAmbientSunHorizon, i.moonAmbientBottom);

                // 3. 1-Layer 2D High Clouds (Cirrus / Altocumulus) - skip behind opaque main clouds!
                float4 high = float4(0.0, 0.0, 0.0, 1.0);
                [branch] if (clouds.transmittance > 0.005)
                {
                    high = CS25DEvaluateHighClouds2D(originWS, direction,
                        sunDir, sunColor, i.ambientTop, i.ambientSunHorizon,
                        moonDir, moonColor, i.moonAmbientTop, rayFootprint);
                }

                // Capture diffuse sky before pinpoint stars/aurora for Delta-Eddington cloud rim bleed
                float3 skyDiffuseBackdrop = sky;
                bool bgVisible = (clouds.transmittance * high.a) > 0.003;
                float animTime = CS25DCloudTime();

                // 4. Stars, Milky Way & Aurora (strict early-out in daylight AND behind opaque clouds!)
                [branch] if (bgVisible)
                {
                    float skyLuma = max(dot(sky, float3(0.2126, 0.7152, 0.0722)), 0.0);

                #if defined(_CLOUDSKY25D_STARS)
                    if (_StarsEnabled > 0.5 || _GalaxyEnabled > 0.5)
                    {
                        float starVis = 1.0;
                        float galVis = 1.0;
                        if (_StarsAutoVisibility > 0.5)
                        {
                            float sLum = rcp(1.0 + 1050.0 * skyLuma);
                            starVis = (sLum * sLum) * (1.0 - smoothstep(-0.095, -0.048, sunDir.y));
                            float gLum = rcp(1.0 + 6500.0 * skyLuma);
                            galVis = (gLum * gLum) * (1.0 - smoothstep(-0.195, -0.112, sunDir.y));
                        }
                        bool wantStars = (_StarsEnabled > 0.5) && (starVis > 1e-4);
                        bool wantGalaxy = (_GalaxyEnabled > 0.5) && (galVis > 1e-4);
                        [branch] if (wantStars || wantGalaxy)
                        {
                            float3 stars = 0.0;
                            float3 galaxy = 0.0;
                            [branch] if (wantStars)
                                stars = CS25DStarsRadiance(direction, rayFootprint, animTime) * starVis;
                            [branch] if (wantGalaxy)
                                galaxy = CS25DGalaxyRadiance(direction, rayFootprint) * galVis;
                            float moonOcc = (_MoonEnabled > 0.5) ? CS25DMoonOcclusion(direction, moonDir, rayFootprint) : 0.0;
                            float3 atmTrans = CS25DSunTransmittance(heightKm, max(direction.y, 0.001));
                            sky += (stars + galaxy) * atmTrans * (1.0 - moonOcc);
                        }
                    }
                #endif

                #if defined(_CLOUDSKY25D_AURORA)
                    [branch] if (_AuroraEnabled > 0.5 && sunDir.y < -0.015 && direction.y > 0.005)
                    {
                        float auroraVis = rcp(1.0 + 480.0 * skyLuma) * (1.0 - smoothstep(-0.10, -0.015, sunDir.y));
                        sky += CS25DEvaluateAurora(heightKm, direction, rayFootprint, animTime, pixelJitter) * auroraVis;
                    }
                #endif
                }

                // 5. Fast 2-Step Spectral Aerial Perspective for distant clouds (with smooth night-sky horizon blend!)
                float3 cloudRadiance = clouds.radiance;
                [branch] if (clouds.transmittance < 0.998 && clouds.meanDistance > 10.0 && _AerialPerspective > 0.001)
                {
                    float3 airT, airR;
                    CS25DEvaluateAerialPerspectiveFast(originWS, direction, sunDir,
                        _AtmosphereAltitude, clouds.meanDistance, _AerialPerspective, airT, airR);
                    float daySolarWeight = smoothstep(-0.16, -0.02, sunDir.y);
                    float3 nightHorizonHaze = (1.0 - airT) * skyDiffuseBackdrop * (1.0 - daySolarWeight);
                    cloudRadiance = airT * cloudRadiance + (1.0 - clouds.transmittance) * (airR * sunColor + nightHorizonHaze);
                }

                // 6. Composite Layers + Soft Translucent Cloud Rim Bleed
                float3 behindLow = high.rgb + high.a * sky;
                float highRimPass = smoothstep(0.16, 0.72, clouds.transmittance);
                float3 diffuseBehind = high.rgb * highRimPass + lerp(1.0, high.a, highRimPass) * skyDiffuseBackdrop;
                float behindLuma = dot(diffuseBehind, float3(0.2126, 0.7152, 0.0722));
                float3 compressedBehind = diffuseBehind / (1.0 + max(behindLuma - 0.90, 0.0) * 0.45);
                float rimOnlyGate = smoothstep(0.015, 0.16, clouds.transmittance);
                float backdropBleed = max(clouds.transportTransmittance - clouds.transmittance, 0.0) * rimOnlyGate * clamp(_BackdropTranslucency, 0.0, 1.5);
                cloudRadiance += backdropBleed * compressedBehind;

                float3 color = cloudRadiance + clouds.transmittance * behindLow;

                // Sun & Moon disks attenuated through clouds
                float diskTransLow = saturate((clouds.transmittance - 0.01) / 0.99);
                diskTransLow = diskTransLow * diskTransLow * sqrt(diskTransLow);
                float highTau = -log(max(saturate(high.a), 1e-4));
                float diskTransHigh = exp(-highTau * 2.6);
                color += celestialDisks * (diskTransLow * diskTransHigh);

                // Watery Sun frosted-glass halo through translucent high clouds
                if (highTau > 0.01 && diskTransLow > 0.005)
                {
                    float sunCos = dot(direction, sunDir);
                    float sunAngSq = max(2.0 - 2.0 * sunCos, 0.0);
                    float sigIn = lerp(0.009, 0.022, saturate(highTau * 0.45));
                    float sigOut = lerp(0.034, 0.082, saturate(highTau * 0.45));
                    float watery = (exp(-0.5 * sunAngSq / (sigIn * sigIn)) * 1.35
                                  + exp(-0.5 * sunAngSq / (sigOut * sigOut)) * 0.18)
                                 * (1.0 - diskTransHigh) * exp(-highTau * 0.48) * diskTransLow
                                 * smoothstep(-0.015, 0.015, direction.y);
                    color += sunColor * CS25DSunTransmittance(heightKm, sunDir.y) * watery;
                }

                // Lunar Corona around moon in night sky
                if (_MoonEnabled > 0.5 && any(moonColor > 0.0) && diskTransLow > 0.01)
                {
                    color += CS25DLunarCorona(direction, moonDir, moonColor, heightKm, highTau) * diskTransLow;
                }

                // Daytime Physical Double Rainbow shimmering in foreground rain mist (visible in front of receding rain clouds!)
                [branch] if (_RainbowEnabled > 0.5 && sunDir.y > 0.002)
                {
                    float fgRainbowMask = lerp(0.32, 0.88, clouds.transmittance);
                    color += CS25DRainbowOptics(direction, sunDir, sunColor, heightKm, rayFootprint) * fgRainbowMask;
                }

                // 7. Twilight Blue Clarity + Auto Exposure + Optional ACES Tonemapping
                float nightActive = (_MoonEnabled > 0.5) ? 1.0 : 0.0;
            #if defined(_CLOUDSKY25D_STARS)
                if (_StarsEnabled > 0.5 || _GalaxyEnabled > 0.5) nightActive = 1.0;
            #endif
            #if defined(_CLOUDSKY25D_AURORA)
                if (_AuroraEnabled > 0.5) nightActive = 1.0;
            #endif
                color = CS25DApplyTwilightBlueClarity(color, sunDir.y, _TwilightBlueClarity);
                float effExposure = _Exposure * CS25DTwilightExposureMultiplier(sunDir.y, _TwilightAutoExposure, nightActive);
                color = max(color * effExposure, 0.0);
            #if defined(_CLOUDSKY25D_TONEMAP)
                color = CS25DToneMap(color);
            #endif
            #if defined(UNITY_COLORSPACE_GAMMA)
                color = LinearToGammaSpace(color);
            #endif
                return float4(color, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
    CustomEditor "CloudSkyLite.Editor.CloudSkyLiteMaterialEditor"
}
