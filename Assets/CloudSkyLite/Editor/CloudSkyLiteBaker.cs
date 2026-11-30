using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CloudSkyLite.Editor
{
    public sealed class CloudSkyLiteAssets
    {
        public Texture2D FormationTex;
        public Texture2D DetailTex;
        public Texture2D HighCloudTex;
        public Texture2D ProfileTex;
        public Texture2D TransmittanceLUT;
        public Texture2D MultiScatteringLUT;
        public Texture2D Sky24hAtlasTex;
    }

    public static class CloudSkyLiteBaker
    {
        public const string Root = "Assets/CloudSkyLite";
        public const string GeneratedRoot = Root + "/Generated";
        public const string PublishRoot = "Assets/CloudSkyLitePublished";
        public const string MainShaderName = "CloudSkyLite/BIRP/Physical 2.5D Sky";
        public const string BakerShaderName = "Hidden/CloudSkyLite/AtmosphereLUTBaker";
        public const string GroundShadowShaderName = "CloudSkyLite/BIRP/Ground Cloud Shadow Cookie";
        public const string ComputeShaderPath = Root + "/Shaders/CloudSkyLiteNoiseGen.compute";

        public const int DefaultCloudTexSize = 1024;
        public const int DefaultPaintTexSize = 512;
        public const float DefaultPaintSpanMeters = 110000f;
        private const double EarthRadiusMeters = 6360000.0;
        public const string DefaultPaintAssetPath = GeneratedRoot + "/CloudLite_PaintMap.png";
        public const string DefaultProfileLutPath = GeneratedRoot + "/CloudLite_ProfileLUT.png";
        public const string GroundShadowCookiePath = GeneratedRoot + "/CloudLite_GroundShadowCookie.asset";
        public const string GroundShadowMaterialPath = GeneratedRoot + "/CloudLite_GroundShadowCookie.mat";
        public const int GroundShadowCookieSize = 256;

        /// <summary>
        /// Broadcast whenever any editor window paints, fills, clears, or undoes a Cloud Paint texture,
        /// keeping Studio inline map and popped-out M-key Sky Map window synced in real time.
        /// </summary>
        public static event Action<Texture2D, RectInt?> OnCloudPaintChanged;

        public static void NotifyCloudPaintChanged(Texture2D paintTex, RectInt? dirtySubRect = null)
        {
            OnCloudPaintChanged?.Invoke(paintTex, dirtySubRect);
        }
        public const int TransmittanceW = 256;
        public const int TransmittanceH = 128;
        public const int MultiScatteringSize = 64;
        public const int SkyAtlasW = 128;
        public const int SkyAtlasSlices = 24;
        public const int SkyAtlasSliceH = 64;
        public const int SkyAtlasH = SkyAtlasSlices * SkyAtlasSliceH; // 1536

        private struct ProfileCoverageKey
        {
            public float Pos;
            public float HeightMult;
            public AnimationCurve Taper;
            public AnimationCurve Extinction;
            public AnimationCurve Erosion;
        }

        [MenuItem("Tools/CloudSkyLite/One-Click Bake Textures & Apply To Scene", priority = -10)]
        public static void OneClickBakeAndApply()
        {
            CloudSkyLiteAssets assets = BakeAllAssets(DefaultCloudTexSize, 1337u, null);
            Material mat = CreateOrUpdateSceneMaterial(assets);
            RenderSettings.skybox = mat;
            SyncSceneLightingForTime(mat, mat.GetFloat("_TimeOfDay"));
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[CloudSkyLite] All 2.5D cloud textures, 24h spectral sky atlas, and VRChat zero-script material are ready: "
                + AssetDatabase.GetAssetPath(mat));
        }

        public static CloudSkyLiteAssets BakeAllAssets(int cloudTexSize = DefaultCloudTexSize, uint seed = 1337u, Material atmosSource = null)
        {
            EnsureFolder(GeneratedRoot);
            cloudTexSize = Mathf.Clamp(Mathf.ClosestPowerOfTwo(cloudTexSize), 256, 2048);

            var result = new CloudSkyLiteAssets();
            try
            {
                EditorUtility.DisplayProgressBar("CloudSkyLite Baker", "Baking 2D seamless cloud streets on GPU...", 0.15f);
                ComputeShader cs = FindComputeShader();
                if (cs == null)
                    throw new InvalidOperationException("CloudSkyLiteNoiseGen.compute not found at " + ComputeShaderPath);

                result.FormationTex = BakeCompute2DToPng(cs, "CSGenerate25DFormation2D", cloudTexSize, seed,
                    GeneratedRoot + "/CloudLite_Formation.png");

                EditorUtility.DisplayProgressBar("CloudSkyLite Baker", "Baking 8x8 padded 3D cauliflower flipbook...", 0.35f);
                result.DetailTex = BakeCompute2DToPng(cs, "CSGenerate25DDetail2D", cloudTexSize, seed + 17u,
                    GeneratedRoot + "/CloudLite_Detail.png");

                EditorUtility.DisplayProgressBar("CloudSkyLite Baker", "Baking 2D high cloud (Cirrus/Altocumulus) atlas...", 0.55f);
                result.HighCloudTex = BakeCompute2DToPng(cs, "CSGenerate25DHighClouds2D", cloudTexSize, seed + 53u,
                    GeneratedRoot + "/CloudLite_HighClouds.png");

                EditorUtility.DisplayProgressBar("CloudSkyLite Baker", "Generating V11 5-tier cloud height profile LUT...", 0.68f);
                Texture2D profileTemp = GenerateProfileLUT();
                try
                {
                    result.ProfileTex = SaveUncompressedLinearPng(profileTemp, DefaultProfileLutPath, TextureWrapMode.Clamp, false, false);
                }
                finally
                {
                    Object.DestroyImmediate(profileTemp);
                }
                // Remove legacy bloated YAML .asset if present so package stays lean
                if (AssetDatabase.LoadAssetAtPath<Object>(GeneratedRoot + "/CloudLite_ProfileLUT.asset") != null)
                    AssetDatabase.DeleteAsset(GeneratedRoot + "/CloudLite_ProfileLUT.asset");
                if (AssetDatabase.LoadAssetAtPath<Object>(GeneratedRoot + "/CloudLite_PaintMap.asset") != null)
                    AssetDatabase.DeleteAsset(GeneratedRoot + "/CloudLite_PaintMap.asset");

                EditorUtility.DisplayProgressBar("CloudSkyLite Baker", "Baking 24-hour 4-band spectral atmosphere LUTs...", 0.82f);
                BakeAtmosphere24hLuts(result, atmosSource, GeneratedRoot);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            return result;
        }

        public static void BakeAtmosphere24hLuts(CloudSkyLiteAssets target, Material atmosSource, string outputDir, string filePrefix = "CloudLite")
        {
            EnsureFolder(outputDir);
            Shader bakerShader = Shader.Find(BakerShaderName);
            if (bakerShader == null)
                throw new InvalidOperationException("Atmosphere baker shader not found: " + BakerShaderName);

            Material bakerMat = new Material(bakerShader);
            try
            {
                float air = atmosSource != null && atmosSource.HasProperty("_AirDensity") ? atmosSource.GetFloat("_AirDensity") : 1.0f;
                float aero = atmosSource != null && atmosSource.HasProperty("_AerosolDensity") ? atmosSource.GetFloat("_AerosolDensity") : 1.0f;
                float ozone = atmosSource != null && atmosSource.HasProperty("_OzoneDensity") ? atmosSource.GetFloat("_OzoneDensity") : 1.0f;
                Vector4 atmoParams = atmosSource != null && atmosSource.HasProperty("_AtmosphereParams")
                    ? atmosSource.GetVector("_AtmosphereParams") : new Vector4(0.80f, 0.972f, 1.0f, 0.0f);
                Color ground = atmosSource != null && atmosSource.HasProperty("_GroundColor")
                    ? atmosSource.GetColor("_GroundColor") : new Color(0.12f, 0.14f, 0.16f, 1f);
                Color linearGround = QualitySettings.activeColorSpace == ColorSpace.Linear ? ground.linear : ground;
                float altMeters = atmosSource != null && atmosSource.HasProperty("_AtmosphereAltitude")
                    ? atmosSource.GetFloat("_AtmosphereAltitude") : 200f;

                bakerMat.SetFloat("_AirDensity", air);
                bakerMat.SetFloat("_AerosolDensity", aero);
                bakerMat.SetFloat("_OzoneDensity", ozone);
                bakerMat.SetVector("_AtmosphereParams", atmoParams);
                bakerMat.SetColor("_GroundColor", linearGround);
                bakerMat.SetFloat("_ObserverHeightKm", Mathf.Clamp(altMeters * 0.001f, 0.003f, 20f));
                bakerMat.SetFloat("_Samples", 36f);

                string prefix = string.IsNullOrWhiteSpace(filePrefix) ? "CloudLite" : filePrefix;
                Texture2D transTex = RenderPassToHalfTexture(bakerMat, 0, TransmittanceW, TransmittanceH, prefix + "_SpectralTransmittance");
                target.TransmittanceLUT = SaveAsset(transTex, $"{outputDir}/{prefix}_SpectralTransmittance.asset");
                bakerMat.SetTexture("_SpectralTransmittanceLUT", target.TransmittanceLUT);

                Texture2D msTex = RenderPassToHalfTexture(bakerMat, 1, MultiScatteringSize, MultiScatteringSize, prefix + "_SpectralMultiScattering");
                target.MultiScatteringLUT = SaveAsset(msTex, $"{outputDir}/{prefix}_SpectralMultiScattering.asset");
                bakerMat.SetTexture("_SpectralMultiScatteringLUT", target.MultiScatteringLUT);

                Texture2D atlasTex = RenderPassToHalfTexture(bakerMat, 2, SkyAtlasW, SkyAtlasH, prefix + "_Sky24hAtlas");
                target.Sky24hAtlasTex = SaveAsset(atlasTex, $"{outputDir}/{prefix}_Sky24hAtlas.asset");
            }
            finally
            {
                Object.DestroyImmediate(bakerMat);
            }
        }

        public static void RebakeAtmosphereForMaterial(Material mat)
        {
            if (mat == null)
                return;
            string matPath = AssetDatabase.GetAssetPath(mat);
            bool isSharedPreset = string.IsNullOrEmpty(matPath)
                               || matPath.Replace('\\', '/').StartsWith(Root + "/Presets/", StringComparison.OrdinalIgnoreCase);
            string dir = isSharedPreset
                ? GeneratedRoot
                : Path.GetDirectoryName(matPath).Replace('\\', '/');
            string prefix = isSharedPreset ? "CloudLite" : SanitizeAssetName(mat.name);
            var holder = new CloudSkyLiteAssets();
            BakeAtmosphere24hLuts(holder, mat, dir, prefix);
            mat.SetTexture("_SpectralTransmittanceLUT", holder.TransmittanceLUT);
            mat.SetTexture("_SpectralMultiScatteringLUT", holder.MultiScatteringLUT);
            mat.SetTexture("_Sky24hAtlasTex", holder.Sky24hAtlasTex);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }

        public static bool AreGeneratedAssetsReady(Material mat = null)
        {
            if (mat != null)
            {
                return mat.GetTexture("_Cloud25DFormTex") != null
                    && mat.GetTexture("_Cloud25DDetailTex") != null
                    && mat.GetTexture("_Cloud25DProfileTex") != null
                    && mat.GetTexture("_Sky24hAtlasTex") != null;
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_Formation.png") != null
                && AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_Detail.png") != null
                && AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_Sky24hAtlas.asset") != null;
        }

        public static CloudSkyLiteAssets LoadExistingOrBake(Material atmosSource = null)
        {
            var assets = new CloudSkyLiteAssets
            {
                FormationTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_Formation.png"),
                DetailTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_Detail.png"),
                HighCloudTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_HighClouds.png"),
                ProfileTex = AssetDatabase.LoadAssetAtPath<Texture2D>(DefaultProfileLutPath)
                          ?? AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_ProfileLUT.asset"),
                TransmittanceLUT = AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_SpectralTransmittance.asset"),
                MultiScatteringLUT = AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_SpectralMultiScattering.asset"),
                Sky24hAtlasTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GeneratedRoot + "/CloudLite_Sky24hAtlas.asset")
            };

            if (assets.FormationTex == null || assets.DetailTex == null || assets.HighCloudTex == null
                || assets.ProfileTex == null || assets.TransmittanceLUT == null
                || assets.MultiScatteringLUT == null || assets.Sky24hAtlasTex == null)
            {
                return BakeAllAssets(DefaultCloudTexSize, 1337u, atmosSource);
            }
            return assets;
        }

        public static string GetScenePublishMaterialPath(Scene scene = default)
        {
            if (!scene.IsValid())
                scene = SceneManager.GetActiveScene();
            string rawName = !string.IsNullOrWhiteSpace(scene.name) ? scene.name.Trim() : "UntitledScene";
            foreach (char invalid in Path.GetInvalidFileNameChars())
                rawName = rawName.Replace(invalid, '_');
            if (string.IsNullOrEmpty(rawName))
                rawName = "UntitledScene";
            return $"{PublishRoot}/{rawName}/{rawName}_SkyLite.mat";
        }

        public static Material CreateOrUpdateSceneMaterial(CloudSkyLiteAssets assets, string targetPath = null, Material copyFrom = null)
        {
            Shader shader = Shader.Find(MainShaderName);
            if (shader == null)
                throw new InvalidOperationException("CloudSkyLite shader not found: " + MainShaderName);

            if (string.IsNullOrEmpty(targetPath))
                targetPath = GetScenePublishMaterialPath();

            EnsureFolder(Path.GetDirectoryName(targetPath).Replace('\\', '/'));
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
            bool isNew = (mat == null);
            if (isNew)
            {
                mat = copyFrom != null ? new Material(copyFrom) : new Material(shader);
                mat.name = Path.GetFileNameWithoutExtension(targetPath);
                mat.shader = shader;
                AssetDatabase.CreateAsset(mat, targetPath);
            }
            else
            {
                if (copyFrom != null && copyFrom != mat)
                    mat.CopyPropertiesFromMaterial(copyFrom);
                mat.shader = shader;
            }

            if (mat.HasProperty("_CloudTime"))
                mat.SetFloat("_CloudTime", -1f);
            BindAssetsToMaterial(mat, assets, isNew);
            SyncKeywords(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static void BindAssetsToMaterial(CloudSkyLiteAssets assets, Material mat) => BindAssetsToMaterial(mat, assets, true);

        public static void BindAssetsToMaterial(Material mat, CloudSkyLiteAssets assets, bool autoWireOptionalCelestials = true)
        {
            if (mat == null || assets == null)
                return;
            if (assets.FormationTex != null) mat.SetTexture("_Cloud25DFormTex", assets.FormationTex);
            if (assets.DetailTex != null) mat.SetTexture("_Cloud25DDetailTex", assets.DetailTex);
            if (assets.HighCloudTex != null) mat.SetTexture("_HighCloud2DTex", assets.HighCloudTex);
            if (assets.ProfileTex != null) mat.SetTexture("_Cloud25DProfileTex", assets.ProfileTex);
            if (assets.TransmittanceLUT != null) mat.SetTexture("_SpectralTransmittanceLUT", assets.TransmittanceLUT);
            if (assets.MultiScatteringLUT != null) mat.SetTexture("_SpectralMultiScatteringLUT", assets.MultiScatteringLUT);
            if (assets.Sky24hAtlasTex != null) mat.SetTexture("_Sky24hAtlasTex", assets.Sky24hAtlasTex);

            if (autoWireOptionalCelestials)
                AutoWireOptionalCloudSkyCelestials(mat);
        }

        public static void SyncKeywords(Material mat)
        {
            if (mat == null)
                return;
            SetKeyword(mat, "_CLOUDSKY25D_TONEMAP", mat.HasProperty("_ToneMap") && mat.GetFloat("_ToneMap") > 0.5f);
            SetKeyword(mat, "_CLOUDSKY25D_HIGH_CLOUDS", mat.HasProperty("_HighClouds") && mat.GetFloat("_HighClouds") > 0.5f);
            bool hasStars = mat.HasProperty("_StarFeature") && mat.GetFloat("_StarFeature") > 0.5f
                         && ((mat.HasProperty("_StarsEnabled") && mat.GetFloat("_StarsEnabled") > 0.5f)
                             || (mat.HasProperty("_GalaxyEnabled") && mat.GetFloat("_GalaxyEnabled") > 0.5f));
            SetKeyword(mat, "_CLOUDSKY25D_STARS", hasStars);
            bool hasAurora = mat.HasProperty("_AuroraFeature") && mat.GetFloat("_AuroraFeature") > 0.5f
                          && mat.HasProperty("_AuroraEnabled") && mat.GetFloat("_AuroraEnabled") > 0.5f;
            SetKeyword(mat, "_CLOUDSKY25D_AURORA", hasAurora);
            bool hasCloudPaint = mat.HasProperty("_UseCloudPaint") && mat.GetFloat("_UseCloudPaint") > 0.5f
                              && mat.HasProperty("_Cloud25DPaintTex") && mat.GetTexture("_Cloud25DPaintTex") != null;
            SetKeyword(mat, "_CLOUDSKY25D_CLOUD_PAINT", hasCloudPaint);
        }

        public static Texture2D EnsureCloudPaintTexture(Material mat = null, string customAssetPath = null)
        {
            if (mat != null && mat.HasProperty("_Cloud25DPaintTex"))
            {
                Texture2D bound = mat.GetTexture("_Cloud25DPaintTex") as Texture2D;
                if (bound != null && bound.isReadable)
                {
                    UpgradePaintTextureResolutionIfNeeded(bound);
                    return bound;
                }
            }

            string assetPath = string.IsNullOrEmpty(customAssetPath) ? DefaultPaintAssetPath : customAssetPath;
            EnsureFolder(Path.GetDirectoryName(assetPath).Replace('\\', '/'));
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null && existing.isReadable)
            {
                UpgradePaintTextureResolutionIfNeeded(existing);
                if (mat != null && mat.HasProperty("_Cloud25DPaintTex"))
                {
                    mat.SetTexture("_Cloud25DPaintTex", existing);
                    EditorUtility.SetDirty(mat);
                }
                return existing;
            }

            var tex = new Texture2D(DefaultPaintTexSize, DefaultPaintTexSize, TextureFormat.RGB24, false, true)
            {
                name = Path.GetFileNameWithoutExtension(assetPath),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0
            };
            ClearCloudPaintTexture(tex);
            Texture2D saved;
            if (assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    saved = SaveUncompressedLinearPng(tex, assetPath, TextureWrapMode.Clamp, true, false);
                }
                finally
                {
                    Object.DestroyImmediate(tex);
                }
            }
            else
            {
                saved = SaveAsset(tex, assetPath);
            }

            if (mat != null && mat.HasProperty("_Cloud25DPaintTex"))
            {
                mat.SetTexture("_Cloud25DPaintTex", saved);
                EditorUtility.SetDirty(mat);
            }
            return saved;
        }

        public static void SaveCloudPaintTextureToDisk(Texture2D tex)
        {
            if (tex == null || !tex.isReadable)
                return;
            string assetPath = AssetDatabase.GetAssetPath(tex);
            if (string.IsNullOrEmpty(assetPath))
                return;

            if (assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                byte[] png = tex.EncodeToPNG();
                if (png != null && png.Length > 0)
                {
                    string fullPath = Path.GetFullPath(assetPath);
                    Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                    File.WriteAllBytes(fullPath, png);
                }
            }
            else
            {
                AssetDatabase.SaveAssetIfDirty(tex);
            }
        }

        public static Texture2D SaveUncompressedLinearPng(
            Texture2D source,
            string pngAssetPath,
            TextureWrapMode wrapMode,
            bool isReadable,
            bool mipmapEnabled)
        {
            byte[] pngBytes = source.EncodeToPNG();
            string fullPath = Path.GetFullPath(pngAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, pngBytes);

            AssetDatabase.ImportAsset(pngAssetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(pngAssetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.isReadable = isReadable;
                importer.mipmapEnabled = mipmapEnabled;
                importer.wrapMode = wrapMode;
                importer.filterMode = FilterMode.Bilinear;
                importer.anisoLevel = 0;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = Mathf.Max(source.width, source.height, 256);
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngAssetPath);
        }

        private static void UpgradePaintTextureResolutionIfNeeded(Texture2D tex)
        {
            if (tex == null || !tex.isReadable || tex.width >= DefaultPaintTexSize)
                return;

            int oldW = tex.width;
            int oldH = tex.height;
            Color[] oldPixels = tex.GetPixels();
            int newS = DefaultPaintTexSize;
            var upgraded = new Color32[newS * newS];
            for (int y = 0; y < newS; ++y)
            {
                float v = y / (float)(newS - 1) * (oldH - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(v), 0, oldH - 1);
                int y1 = Mathf.Min(y0 + 1, oldH - 1);
                float fy = v - y0;
                for (int x = 0; x < newS; ++x)
                {
                    float u = x / (float)(newS - 1) * (oldW - 1);
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, oldW - 1);
                    int x1 = Mathf.Min(x0 + 1, oldW - 1);
                    float fx = u - x0;
                    Color c0 = Color.Lerp(oldPixels[y0 * oldW + x0], oldPixels[y0 * oldW + x1], fx);
                    Color c1 = Color.Lerp(oldPixels[y1 * oldW + x0], oldPixels[y1 * oldW + x1], fx);
                    Color c = Color.Lerp(c0, c1, fy);
                    c.a = 1f;
                    upgraded[y * newS + x] = c;
                }
            }
            tex.Reinitialize(newS, newS, TextureFormat.RGB24, false);
            tex.SetPixels32(upgraded);
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
            SaveCloudPaintTextureToDisk(tex);
        }

        public static void ClearCloudPaintTexture(Texture2D tex)
        {
            FillCloudPaintTexture(tex, new Color32(0, 0, 0, 255));
        }

        public static void FillCloudPaintTexture(Texture2D tex, Color32 fill)
        {
            if (tex == null)
                return;
            fill.a = 255;
            var pixels = new Color32[tex.width * tex.height];
            for (int i = 0; i < pixels.Length; ++i)
                pixels[i] = fill;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
        }

        /// <summary>
        /// Exact 1:1 C# twin of CS25DSampleMacro2D's world-XZ -> paintUV mapping.
        /// </summary>
        public static Vector2 WorldXZToPaintUV(Vector2 worldXZ, Vector2 centerXZ, float spanM, bool domeMode)
        {
            Vector2 relXZ = worldXZ - centerXZ;
            spanM = Mathf.Max(spanM, 2000f);
            if (domeMode)
            {
                float maxR = spanM * 0.5f;
                float knee = maxR * 0.115f;
                float r = relXZ.magnitude;
                float factor = 0.5f * (maxR + knee) / (maxR * (r + knee));
                return relXZ * factor + new Vector2(0.5f, 0.5f);
            }
            return relXZ / spanM + new Vector2(0.5f, 0.5f);
        }

        /// <summary>
        /// Exact analytic inverse of WorldXZToPaintUV (for mouse hover distance/coordinate telemetry).
        /// </summary>
        public static Vector2 PaintUVToWorldXZ(Vector2 paintUV, Vector2 centerXZ, float spanM, bool domeMode)
        {
            Vector2 dUV = paintUV - new Vector2(0.5f, 0.5f);
            spanM = Mathf.Max(spanM, 2000f);
            if (!domeMode)
                return centerXZ + dUV * spanM;

            float rho = dUV.magnitude * 2f;
            if (rho <= 1e-5f)
                return centerXZ;
            float maxR = spanM * 0.5f;
            float knee = maxR * 0.115f;
            float denom = Mathf.Max(maxR * (1f - rho) + knee, maxR * 0.015f);
            float r = (rho * maxR * knee) / denom;
            return centerXZ + (dUV / (rho * 0.5f)) * r;
        }

        /// <summary>
        /// Intersects a world-space camera ray with the curved Earth cloud layer at targetAltM.
        /// </summary>
        public static bool TryIntersectCloudShellXZ(Vector3 originWS, Vector3 rayDirWS, float targetAltM, float maxCloudDistM,
            out Vector2 hitWorldXZ, out float hitDistM, out bool directSkyHit)
        {
            Vector3 dir = rayDirWS.sqrMagnitude > 1e-6f ? rayDirWS.normalized : Vector3.forward;
            directSkyHit = dir.y > -0.02f;
            if (!directSkyHit)
            {
                Vector2 flat = new Vector2(dir.x, dir.z);
                if (flat.sqrMagnitude < 1e-5f) flat = Vector2.up;
                flat.Normalize();
                dir = new Vector3(flat.x, 0.015f, flat.y).normalized;
            }

            double ox = originWS.x;
            double oy = originWS.y + EarthRadiusMeters;
            double oz = originWS.z;
            double rShell = EarthRadiusMeters + Math.Max(targetAltM, 150.0);
            double b = ox * dir.x + oy * dir.y + oz * dir.z;
            double r2 = ox * ox + oy * oy + oz * oz;
            double c = r2 - rShell * rShell;
            double disc = b * b - c;
            if (disc < 0.0)
            {
                hitDistM = maxCloudDistM;
                hitWorldXZ = new Vector2(originWS.x + dir.x * maxCloudDistM, originWS.z + dir.z * maxCloudDistM);
                return false;
            }

            double t = -b + Math.Sqrt(disc);
            if (t < 0.0) t = 0.0;
            hitDistM = Mathf.Min((float)t, Mathf.Max(maxCloudDistM, 5000f));
            hitWorldXZ = new Vector2(originWS.x + dir.x * hitDistM, originWS.z + dir.z * hitDistM);
            return true;
        }

        public static RectInt StampCloudPaintRadialBrush(
            Texture2D tex,
            Vector2 uvCenter,
            float radiusNormalized,
            float strength,
            Color targetChannel,
            bool organicCloudShape = true,
            float seedPhase = -1f)
        {
            if (tex == null)
                return new RectInt(0, 0, 0, 0);

            int w = tex.width;
            int h = tex.height;
            float baseRadPx = Mathf.Max(radiusNormalized * w, 1.5f);
            float outerScale = organicCloudShape ? 1.24f : 1.0f;
            float maxRadPx = baseRadPx * outerScale;
            float cx = Mathf.Clamp01(uvCenter.x) * (w - 1);
            float cy = Mathf.Clamp01(uvCenter.y) * (h - 1);
            int xMin = Mathf.Max(0, Mathf.FloorToInt(cx - maxRadPx));
            int xMax = Mathf.Min(w - 1, Mathf.CeilToInt(cx + maxRadPx));
            int yMin = Mathf.Max(0, Mathf.FloorToInt(cy - maxRadPx));
            int yMax = Mathf.Min(h - 1, Mathf.CeilToInt(cy + maxRadPx));

            float invBaseRad = 1f / baseRadPx;
            float str = Mathf.Clamp01(strength);
            float phase = seedPhase >= 0f ? seedPhase : (uvCenter.x * 37.1f + uvCenter.y * 91.7f);
            float ang = phase * 2.1f;
            float ca = Mathf.Cos(ang);
            float sa = Mathf.Sin(ang);

            bool fastRaw = tex.format == TextureFormat.RGB24 || tex.format == TextureFormat.RGBA32;
            int stride = tex.format == TextureFormat.RGBA32 ? 4 : 3;
            float trgR = targetChannel.r * 255f;
            float trgG = targetChannel.g * 255f;
            float trgB = targetChannel.b * 255f;

            if (fastRaw)
            {
                // Zero-GC direct NativeArray<byte> write (eliminates ~1MB managed heap allocation per drag frame!)
                NativeArray<byte> raw = tex.GetRawTextureData<byte>();
                for (int y = yMin; y <= yMax; ++y)
                {
                    float dy = (y - cy) * invBaseRad;
                    int rowBase = y * w * stride;
                    for (int x = xMin; x <= xMax; ++x)
                    {
                        float dx = (x - cx) * invBaseRad;
                        float falloff = EvalBrushFalloff(dx, dy, ca, sa, phase, organicCloudShape);
                        float t = Mathf.Clamp01(falloff * str);
                        if (t <= 0.002f)
                            continue;
                        int off = rowBase + x * stride;
                        raw[off]     = (byte)Mathf.Clamp(Mathf.RoundToInt(raw[off]     + (trgR - raw[off])     * t), 0, 255);
                        raw[off + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(raw[off + 1] + (trgG - raw[off + 1]) * t), 0, 255);
                        raw[off + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(raw[off + 2] + (trgB - raw[off + 2]) * t), 0, 255);
                        if (stride == 4) raw[off + 3] = 255;
                    }
                }
            }
            else
            {
                Color32[] pixels = tex.GetPixels32();
                for (int y = yMin; y <= yMax; ++y)
                {
                    float dy = (y - cy) * invBaseRad;
                    for (int x = xMin; x <= xMax; ++x)
                    {
                        float dx = (x - cx) * invBaseRad;
                        float falloff = EvalBrushFalloff(dx, dy, ca, sa, phase, organicCloudShape);
                        float t = Mathf.Clamp01(falloff * str);
                        if (t <= 0.002f)
                            continue;
                        int idx = y * w + x;
                        Color next = Color.Lerp(pixels[idx], targetChannel, t);
                        next.a = 1f;
                        pixels[idx] = next;
                    }
                }
                tex.SetPixels32(pixels);
            }

            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
            return new RectInt(xMin, yMin, Mathf.Max(1, xMax - xMin + 1), Mathf.Max(1, yMax - yMin + 1));
        }

        private static float EvalBrushFalloff(float dx, float dy, float ca, float sa, float phase, bool organicCloudShape)
        {
            if (organicCloudShape)
            {
                float rx = (dx * ca - dy * sa) * 0.86f;
                float ry = (dx * sa + dy * ca) * 1.08f;
                float dist = Mathf.Sqrt(rx * rx + ry * ry);
                if (dist >= 1.22f)
                    return 0f;
                float n1 = FastValueNoise2D(rx * 2.6f + phase, ry * 2.6f - phase * 0.7f);
                float n2 = FastValueNoise2D(rx * 5.4f - phase * 1.3f, ry * 5.4f + phase * 0.9f);
                float n3 = FastValueNoise2D(rx * 10.8f + 4.1f, ry * 10.8f - 2.7f);
                float billow = (1f - Mathf.Abs(n1 * 2f - 1f)) * 0.52f
                             + (1f - Mathf.Abs(n2 * 2f - 1f)) * 0.31f
                             + n3 * 0.17f;
                float warpedDist = dist - (billow - 0.44f) * 0.46f;
                float falloff = Mathf.Clamp01(1f - warpedDist);
                falloff = falloff * falloff * (3f - 2f * falloff);
                return falloff * Mathf.Lerp(0.76f, 1.08f, billow);
            }
            float d2 = dx * dx + dy * dy;
            if (d2 >= 1f)
                return 0f;
            float f = 1f - Mathf.Sqrt(d2);
            return f * f * (3f - 2f * f);
        }

        private static float FastHash2D(int ix, int iy)
        {
            uint n = (uint)(ix * 374761393 + iy * 668265263);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFu) * (1f / 65535f);
        }

        private static float FastValueNoise2D(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = FastHash2D(ix, iy);
            float b = FastHash2D(ix + 1, iy);
            float c = FastHash2D(ix, iy + 1);
            float d = FastHash2D(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>
        /// Builds or incrementally updates an in-game M-Map style natural weather radar display texture from raw RGB paintTex.
        /// </summary>
        public static void SyncTacticalMapDisplayTexture(Texture2D paintTex, ref Texture2D displayTex, bool naturalCloudView, RectInt? dirtySubRect = null)
        {
            if (paintTex == null)
                return;

            int w = paintTex.width;
            int h = paintTex.height;
            bool fullRebuild = displayTex == null || displayTex.width != w || displayTex.height != h || !dirtySubRect.HasValue;

            if (displayTex == null || displayTex.width != w || displayTex.height != h)
            {
                if (displayTex != null)
                    Object.DestroyImmediate(displayTex);
                displayTex = new Texture2D(w, h, TextureFormat.RGB24, false, false)
                {
                    name = "CloudLite_TacticalMapDisplay",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                fullRebuild = true;
            }

            int x0 = fullRebuild ? 0 : Mathf.Clamp(dirtySubRect.Value.xMin, 0, w - 1);
            int x1 = fullRebuild ? (w - 1) : Mathf.Clamp(dirtySubRect.Value.xMax - 1, 0, w - 1);
            int y0 = fullRebuild ? 0 : Mathf.Clamp(dirtySubRect.Value.yMin, 0, h - 1);
            int y1 = fullRebuild ? (h - 1) : Mathf.Clamp(dirtySubRect.Value.yMax - 1, 0, h - 1);

            float invW = 1f / Mathf.Max(w - 1, 1);
            float invH = 1f / Mathf.Max(h - 1, 1);

            bool fastSrc = paintTex.format == TextureFormat.RGB24 || paintTex.format == TextureFormat.RGBA32;
            int srcStride = paintTex.format == TextureFormat.RGBA32 ? 4 : 3;
            NativeArray<byte> dstRaw = displayTex.GetRawTextureData<byte>();

            if (fastSrc)
            {
                // Zero-GC direct NativeArray<byte> update for silky 120fps brush painting!
                NativeArray<byte> srcRaw = paintTex.GetRawTextureData<byte>();
                for (int y = y0; y <= y1; ++y)
                {
                    float ny = y * invH * 2f - 1f;
                    int srcRow = y * w * srcStride;
                    int dstRow = y * w * 3;
                    for (int x = x0; x <= x1; ++x)
                    {
                        int sOff = srcRow + x * srcStride;
                        int dOff = dstRow + x * 3;
                        byte pr = srcRaw[sOff];
                        byte pg = srcRaw[sOff + 1];
                        byte pb = srcRaw[sOff + 2];
                        if (!naturalCloudView)
                        {
                            dstRaw[dOff] = pr;
                            dstRaw[dOff + 1] = pg;
                            dstRaw[dOff + 2] = pb;
                            continue;
                        }
                        EvalTacticalMapPixel(x * invW * 2f - 1f, ny, pr, pg, pb, out byte orB, out byte ogB, out byte obB);
                        dstRaw[dOff] = orB;
                        dstRaw[dOff + 1] = ogB;
                        dstRaw[dOff + 2] = obB;
                    }
                }
            }
            else
            {
                Color32[] src = paintTex.GetPixels32();
                for (int y = y0; y <= y1; ++y)
                {
                    float ny = y * invH * 2f - 1f;
                    int dstRow = y * w * 3;
                    for (int x = x0; x <= x1; ++x)
                    {
                        Color32 p = src[y * w + x];
                        int dOff = dstRow + x * 3;
                        if (!naturalCloudView)
                        {
                            dstRaw[dOff] = p.r;
                            dstRaw[dOff + 1] = p.g;
                            dstRaw[dOff + 2] = p.b;
                            continue;
                        }
                        EvalTacticalMapPixel(x * invW * 2f - 1f, ny, p.r, p.g, p.b, out byte orB, out byte ogB, out byte obB);
                        dstRaw[dOff] = orB;
                        dstRaw[dOff + 1] = ogB;
                        dstRaw[dOff + 2] = obB;
                    }
                }
            }

            displayTex.Apply(false, false);
        }

        private static void EvalTacticalMapPixel(float nx, float ny, byte pr, byte pg, byte pb, out byte outR, out byte outG, out byte outB)
        {
            float rad = Mathf.Sqrt(nx * nx + ny * ny);
            float domeBand = Mathf.Clamp01(1f - Mathf.Abs(rad - 0.55f) * 1.2f);
            float bgHint = FastValueNoise2D(nx * 6.5f + 1.2f, ny * 6.5f - 0.8f) * 0.035f;
            float br = 0.055f + domeBand * 0.030f + bgHint * 0.6f;
            float bg = 0.098f + domeBand * 0.062f + bgHint * 0.85f;
            float bb = 0.165f + domeBand * 0.095f + bgHint * 1.15f;
            if (rad > 0.96f)
            {
                br *= 0.68f;
                bg *= 0.68f;
                bb *= 0.72f;
            }

            float rMask = pr * (1f / 255f);
            float gMask = pg * (1f / 255f);
            float bMask = pb * (1f / 255f);

            if (rMask > 0.004f)
            {
                float rim = rMask * (1f - rMask) * 4f;
                br = Mathf.Lerp(br, 0.08f + rim * 0.12f, rMask * 0.88f);
                bg = Mathf.Lerp(bg, 0.36f + rim * 0.22f, rMask * 0.88f);
                bb = Mathf.Lerp(bb, 0.66f + rim * 0.20f, rMask * 0.92f);
            }
            if (gMask > 0.004f)
            {
                float puffCore = Mathf.SmoothStep(0.18f, 0.88f, gMask);
                float alpha = Mathf.Clamp01(gMask * 1.08f);
                br = Mathf.Lerp(br, Mathf.Lerp(0.46f, 0.94f, puffCore), alpha);
                bg = Mathf.Lerp(bg, Mathf.Lerp(0.60f, 0.97f, puffCore), alpha);
                bb = Mathf.Lerp(bb, Mathf.Lerp(0.78f, 1.00f, puffCore), alpha);
            }
            if (bMask > 0.004f)
            {
                float bankCore = Mathf.SmoothStep(0.15f, 0.85f, bMask);
                float alpha = Mathf.Clamp01(bMask * 1.08f);
                br = Mathf.Lerp(br, Mathf.Lerp(0.24f, 0.50f, bankCore), alpha);
                bg = Mathf.Lerp(bg, Mathf.Lerp(0.32f, 0.58f, bankCore), alpha);
                bb = Mathf.Lerp(bb, Mathf.Lerp(0.48f, 0.76f, bankCore), alpha);
            }

            outR = (byte)Mathf.Clamp(Mathf.RoundToInt(br * 255f), 0, 255);
            outG = (byte)Mathf.Clamp(Mathf.RoundToInt(bg * 255f), 0, 255);
            outB = (byte)Mathf.Clamp(Mathf.RoundToInt(bb * 255f), 0, 255);
        }

        public static Vector3 EvaluateSunDirectionFromClock(float hour, float latitudeTiltDeg, float azimuthOffsetDeg)
        {
            float theta = (hour - 6f) * (Mathf.PI / 12f);
            float tiltRad = Mathf.Clamp(latitudeTiltDeg, 0f, 75f) * Mathf.Deg2Rad;
            float azRad = azimuthOffsetDeg * Mathf.Deg2Rad;
            Vector3 localSun = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Cos(tiltRad), -Mathf.Sin(theta) * Mathf.Sin(tiltRad));
            float sA = Mathf.Sin(azRad);
            float cA = Mathf.Cos(azRad);
            return new Vector3(localSun.x * cA - localSun.z * sA, localSun.y, localSun.x * sA + localSun.z * cA).normalized;
        }

        public static void SyncSceneLightingForTime(Material skyMat, float hour)
        {
            if (skyMat == null)
                return;
            float tilt = skyMat.HasProperty("_SunLatitudeTilt") ? skyMat.GetFloat("_SunLatitudeTilt") : 28f;
            float az = skyMat.HasProperty("_SunAzimuthOffset") ? skyMat.GetFloat("_SunAzimuthOffset") : 0f;
            Vector3 sunDir = EvaluateSunDirectionFromClock(hour, tilt, az);
            skyMat.SetFloat("_TimeOfDay", hour);
            skyMat.SetVector("_SunDirection", sunDir);

            Light sunLight = RenderSettings.sun;
            if (sunLight == null)
            {
                Light[] lights = Object.FindObjectsOfType<Light>();
                for (int i = 0; i < lights.Length; ++i)
                {
                    if (lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                    {
                        sunLight = lights[i];
                        RenderSettings.sun = sunLight;
                        break;
                    }
                }
            }

            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.04f, 0.28f, sunDir.y));
            float warm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, 0.42f, sunDir.y));
            float twilight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.12f, -0.01f, sunDir.y))
                           * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, 0.14f, sunDir.y)));

            if (sunLight != null)
            {
                sunLight.transform.rotation = Quaternion.LookRotation(-sunDir);
                sunLight.color = Color.Lerp(new Color(1.0f, 0.50f, 0.25f), new Color(1.0f, 0.97f, 0.92f), warm);
                sunLight.intensity = Mathf.Lerp(0.02f, 1.15f, day);
                EditorUtility.SetDirty(sunLight);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            Color daySky = Color.Lerp(new Color(0.36f, 0.28f, 0.26f), new Color(0.48f, 0.62f, 0.78f), warm);
            Color baseSky = Color.Lerp(new Color(0.04f, 0.06f, 0.11f), daySky, day);
            RenderSettings.ambientSkyColor = Color.Lerp(baseSky, new Color(0.11f, 0.24f, 0.48f), twilight * 0.78f);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientSkyColor * 0.62f, new Color(0.30f, 0.18f, 0.16f), twilight * 0.60f);
            RenderSettings.ambientGroundColor = new Color(0.11f, 0.12f, 0.14f) * Mathf.Lerp(0.20f, 1.0f, Mathf.Max(day, twilight * 0.35f));

            SyncGroundCloudShadowCookie(skyMat, sunDir.y);
        }

        // ====================================================================
        // VRChat 零脚本地面动态云影投射 (256x256 CustomRenderTexture Light Cookie)
        // ====================================================================
        public static Light FindPrimaryDirectionalLight()
        {
            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
                return RenderSettings.sun;
            Light[] lights = Object.FindObjectsOfType<Light>();
            for (int i = 0; i < lights.Length; ++i)
            {
                if (lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                    return lights[i];
            }
            return null;
        }

        public static Material GetGroundShadowMaterial()
        {
            return AssetDatabase.LoadAssetAtPath<Material>(GroundShadowMaterialPath);
        }

        public static CustomRenderTexture GetGroundShadowCookie()
        {
            return AssetDatabase.LoadAssetAtPath<CustomRenderTexture>(GroundShadowCookiePath);
        }

        public static bool IsGroundCloudShadowEnabled()
        {
            Light sun = FindPrimaryDirectionalLight();
            CustomRenderTexture crt = GetGroundShadowCookie();
            return sun != null && crt != null && sun.cookie == crt;
        }

        public static CustomRenderTexture EnableGroundCloudShadowCookie(
            Material skyMat,
            float strength = 0.58f,
            float softness = 0.18f,
            float cookieSizeMeters = 420f)
        {
            EnsureFolder(GeneratedRoot);
            Shader shadowShader = Shader.Find(GroundShadowShaderName);
            if (shadowShader == null)
                throw new InvalidOperationException("Ground cloud shadow shader not found: " + GroundShadowShaderName);

            Material cookieMat = AssetDatabase.LoadAssetAtPath<Material>(GroundShadowMaterialPath);
            if (cookieMat == null)
            {
                cookieMat = new Material(shadowShader) { name = "CloudLite_GroundShadowCookie" };
                AssetDatabase.CreateAsset(cookieMat, GroundShadowMaterialPath);
            }
            else
            {
                cookieMat.shader = shadowShader;
            }

            cookieMat.SetFloat("_ShadowStrength", Mathf.Clamp(strength, 0f, 0.90f));
            cookieMat.SetFloat("_ShadowSoftness", Mathf.Clamp(softness, 0.03f, 0.50f));
            EditorUtility.SetDirty(cookieMat);

            CustomRenderTexture crt = AssetDatabase.LoadAssetAtPath<CustomRenderTexture>(GroundShadowCookiePath);
            if (crt == null)
            {
                crt = new CustomRenderTexture(GroundShadowCookieSize, GroundShadowCookieSize, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = "CloudLite_GroundShadowCookie",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 0,
                    useMipMap = false,
                    autoGenerateMips = false,
                    initializationMode = CustomRenderTextureUpdateMode.OnLoad,
                    initializationSource = CustomRenderTextureInitializationSource.TextureAndColor,
                    initializationColor = Color.white,
                    updateMode = CustomRenderTextureUpdateMode.Realtime,
                    doubleBuffered = false,
                    material = cookieMat
                };
                AssetDatabase.CreateAsset(crt, GroundShadowCookiePath);
            }
            else
            {
                crt.material = cookieMat;
                crt.initializationSource = CustomRenderTextureInitializationSource.TextureAndColor;
                crt.initializationColor = Color.white;
                crt.initializationMaterial = null;
                crt.updateMode = CustomRenderTextureUpdateMode.Realtime;
                crt.wrapMode = TextureWrapMode.Repeat;
                crt.filterMode = FilterMode.Bilinear;
            }

            Light sun = FindPrimaryDirectionalLight();
            if (sun != null)
            {
                Undo.RecordObject(sun, "Enable CloudSkyLite Ground Cloud Shadows");
                sun.cookie = crt;
                sun.cookieSize = Mathf.Clamp(cookieSizeMeters, 40f, 2400f);
                EditorUtility.SetDirty(sun);
            }

            SyncGroundCloudShadowCookie(skyMat);
            crt.Update(1);
            EditorUtility.SetDirty(crt);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            return crt;
        }

        public static void DisableGroundCloudShadowCookie()
        {
            Light sun = FindPrimaryDirectionalLight();
            CustomRenderTexture crt = GetGroundShadowCookie();
            if (sun != null && (crt == null || sun.cookie == crt))
            {
                Undo.RecordObject(sun, "Disable CloudSkyLite Ground Cloud Shadows");
                sun.cookie = null;
                EditorUtility.SetDirty(sun);
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            }
        }

        public static void SyncGroundCloudShadowCookie(Material skyMat, float? sunDirYOverride = null)
        {
            if (skyMat == null)
                return;
            Material cookieMat = GetGroundShadowMaterial();
            CustomRenderTexture crt = GetGroundShadowCookie();
            if (cookieMat == null || crt == null)
                return;

            if (skyMat.HasProperty("_Cloud25DFormTex"))
                cookieMat.SetTexture("_Cloud25DFormTex", skyMat.GetTexture("_Cloud25DFormTex"));
            if (skyMat.HasProperty("_CloudCoverage"))
                cookieMat.SetFloat("_CloudCoverage", skyMat.GetFloat("_CloudCoverage"));
            if (skyMat.HasProperty("_CloudScale"))
                cookieMat.SetFloat("_CloudScale", skyMat.GetFloat("_CloudScale"));
            if (skyMat.HasProperty("_EvolutionSpeed"))
                cookieMat.SetFloat("_EvolutionSpeed", skyMat.GetFloat("_EvolutionSpeed"));
            if (skyMat.HasProperty("_Wind"))
                cookieMat.SetVector("_Wind", skyMat.GetVector("_Wind"));
            if (skyMat.HasProperty("_CloudTime"))
                cookieMat.SetFloat("_CloudTime", skyMat.GetFloat("_CloudTime"));
            if (skyMat.HasProperty("_CloudSeedOffset"))
                cookieMat.SetVector("_CloudSeedOffset", skyMat.GetVector("_CloudSeedOffset"));

            float sunY;
            if (sunDirYOverride.HasValue)
            {
                sunY = sunDirYOverride.Value;
            }
            else
            {
                Light sun = FindPrimaryDirectionalLight();
                sunY = sun != null ? -sun.transform.forward.y : 0.4f;
            }
            float dayFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, 0.16f, sunY));
            cookieMat.SetFloat("_SunShadowFade", dayFade);
            EditorUtility.SetDirty(cookieMat);

            if (crt.IsCreated() || IsGroundCloudShadowEnabled())
            {
                if (!crt.IsCreated())
                    crt.Create();
                // Pass 1 renders synchronously for immediate SceneView & batch capture feedback;
                // Pass 0 (CustomRenderTextureVertexShader) drives zero-script realtime GPU updates in VRChat!
                RenderTexture prevActive = RenderTexture.active;
                try
                {
                    Graphics.Blit(Texture2D.whiteTexture, crt, cookieMat, 1);
                }
                finally
                {
                    RenderTexture.active = prevActive;
                }
                crt.Update(1);
            }
        }

        public static void ExportUnityPackage()
        {
            string savePath = EditorUtility.SaveFilePanel(
                CloudSkyLiteLoc.Tr("导出 CloudSkyLite 纯净发布包", "CloudSkyLite パッケージ書き出し", "Export Clean CloudSkyLite Package"),
                "", "CloudSkyLite-BIRP-PC-v1.0.0.unitypackage", "unitypackage");
            if (string.IsNullOrEmpty(savePath))
                return;
            ExportCleanUnityPackage(savePath);
        }

        /// <summary>
        /// 白名单纯净导出 .unitypackage：严格排除预览工程专用自动弹窗脚本 (CloudSkyLitePreviewSetup.cs)、
        /// 演示测试场景与测试石台材质，确保导入任何正式 VRChat 世界工程零侵入、零垃圾资产！
        /// </summary>
        public static void ExportCleanUnityPackage(string savePath)
        {
            if (string.IsNullOrEmpty(savePath))
                return;

            var exportPaths = new List<string>();
            void AddMatchingAssets(string folder, Predicate<string> accept)
            {
                if (!AssetDatabase.IsValidFolder(folder))
                    return;
                string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { folder });
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string g in guids)
                {
                    string p = AssetDatabase.GUIDToAssetPath(g);
                    if (string.IsNullOrEmpty(p) || AssetDatabase.IsValidFolder(p) || !seen.Add(p))
                        continue;
                    if (accept(p))
                        exportPaths.Add(p);
                }
            }

            AddMatchingAssets(Root + "/Shaders", _ => true);
            AddMatchingAssets(Root + "/Documentation", _ => true);
            string licensePath = Root + "/LICENSE.txt";
            if (File.Exists(Path.GetFullPath(licensePath)))
                exportPaths.Add(licensePath);
            AddMatchingAssets(Root + "/Generated", p => !p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                                                     || p.IndexOf("CloudLite_Sky24hAtlas", StringComparison.OrdinalIgnoreCase) >= 0
                                                     || p.IndexOf("CloudLite_Spectral", StringComparison.OrdinalIgnoreCase) >= 0
                                                     || p.IndexOf("CloudLite_GroundShadowCookie", StringComparison.OrdinalIgnoreCase) >= 0);
            AddMatchingAssets(Root + "/Editor", p =>
                p.IndexOf("CloudSkyLitePreviewSetup", StringComparison.OrdinalIgnoreCase) < 0);
            AddMatchingAssets(Root + "/Presets", p =>
                Path.GetFileName(p).StartsWith("0", StringComparison.OrdinalIgnoreCase));

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(savePath)));
            AssetDatabase.ExportPackage(exportPaths.ToArray(), savePath, ExportPackageOptions.Default);
            Debug.Log($"[CloudSkyLite] Exported clean whitelist unitypackage ({exportPaths.Count} assets, 0 preview/auto-open scripts) -> {savePath}");
        }

        private static string SanitizeAssetName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "CloudLite";
            string s = raw.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        /// <summary>
        /// Renders a single channel (0=RGB, 1=R, 2=G, 3=B, 4=A) of any 2D texture for the Texture Lab inspector.
        /// </summary>
        public static Texture2D BuildChannelPreview(Texture source, int channelMode, Texture2D reuse = null)
        {
            if (source == null)
                return null;
            const int size = 192;
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture prev = RenderTexture.active;
            Texture2D tex = reuse;
            if (tex == null || tex.width != size || tex.height != size)
            {
                if (tex != null) Object.DestroyImmediate(tex);
                tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
            }
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                if (channelMode > 0)
                {
                    Color[] px = tex.GetPixels();
                    for (int i = 0; i < px.Length; ++i)
                    {
                        float v = channelMode == 1 ? px[i].r : (channelMode == 2 ? px[i].g : (channelMode == 3 ? px[i].b : px[i].a));
                        px[i] = new Color(v, v, v, 1f);
                    }
                    tex.SetPixels(px);
                }
                tex.Apply(false, false);
                return tex;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static void AutoWireOptionalCloudSkyCelestials(Material mat)
        {
            if (mat.GetTexture("_MoonAlbedoTex") == null)
            {
                Texture2D moon = FindFirstTexture("Assets/CloudSky/Textures/Celestial", "moon");
                if (moon != null) mat.SetTexture("_MoonAlbedoTex", moon);
            }
            if (mat.GetTexture("_ObservedGalaxyTex") == null)
            {
                Texture2D gal = FindFirstTexture("Assets/CloudSky/Textures/Celestial", "svs")
                             ?? FindFirstTexture("Assets/CloudSky/Textures/Celestial", "galaxy")
                             ?? FindFirstTexture("Assets/CloudSky/Textures/Celestial", "milky");
                if (gal != null) mat.SetTexture("_ObservedGalaxyTex", gal);
            }
            if (mat.GetTexture("_RealStarData") == null)
            {
                Texture2D stars = FindFirstTexture("Assets/CloudSky/Generated/RealSky", "star")
                               ?? FindFirstTexture("Assets/CloudSky/Generated/RealSky", "hyg");
                if (stars != null)
                {
                    mat.SetTexture("_RealStarData", stars);
                    mat.SetFloat("_StarSource", 1f);
                }
            }
        }

        private static Texture2D FindFirstTexture(string folder, string nameHint)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                return null;
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            for (int i = 0; i < guids.Length; ++i)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.IndexOf(nameHint, StringComparison.OrdinalIgnoreCase) >= 0)
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return null;
        }

        private static ComputeShader FindComputeShader()
        {
            ComputeShader cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(ComputeShaderPath);
            if (cs != null)
                return cs;
            string[] guids = AssetDatabase.FindAssets("CloudSkyLiteNoiseGen t:ComputeShader");
            if (guids.Length > 0)
                return AssetDatabase.LoadAssetAtPath<ComputeShader>(AssetDatabase.GUIDToAssetPath(guids[0]));
            return null;
        }

        private static Texture2D BakeCompute2DToPng(ComputeShader cs, string kernelName, int size, uint seed, string pngAssetPath)
        {
            int kernel = cs.FindKernel(kernelName);
            int pixelCount = size * size;
            uint[] rawPacked = new uint[pixelCount];
            var buffer = new ComputeBuffer(pixelCount, sizeof(uint));
            try
            {
                cs.SetBuffer(kernel, "_OutPixels", buffer);
                cs.SetInt("_Width", size);
                cs.SetInt("_Height", size);
                cs.SetInt("_Seed", unchecked((int)seed));
                int groups = Mathf.CeilToInt(size / 8f);
                cs.Dispatch(kernel, groups, groups, 1);
                buffer.GetData(rawPacked);
            }
            finally
            {
                buffer.Release();
            }

            var colors = new Color32[pixelCount];
            for (int i = 0; i < pixelCount; ++i)
            {
                uint p = rawPacked[i];
                colors[i] = new Color32(
                    (byte)(p & 0xFFu),
                    (byte)((p >> 8) & 0xFFu),
                    (byte)((p >> 16) & 0xFFu),
                    (byte)((p >> 24) & 0xFFu));
            }

            var temp = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            try
            {
                temp.SetPixels32(colors);
                temp.Apply(false, false);
                byte[] pngBytes = temp.EncodeToPNG();
                string fullPath = Path.GetFullPath(pngAssetPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.WriteAllBytes(fullPath, pngBytes);
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }

            AssetDatabase.ImportAsset(pngAssetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(pngAssetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 0;
                importer.maxTextureSize = Mathf.Max(size, 1024);
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngAssetPath);
        }

        private static AnimationCurve MakeSmoothProfileCurve(params (float t, float v)[] pts)
        {
            var keys = new Keyframe[pts.Length];
            for (int i = 0; i < pts.Length; ++i)
                keys[i] = new Keyframe(pts[i].t, pts[i].v);

            var curve = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; ++i)
            {
                float prevT = i > 0 ? pts[i - 1].t : pts[i].t;
                float prevV = i > 0 ? pts[i - 1].v : pts[i].v;
                float nextT = i < pts.Length - 1 ? pts[i + 1].t : pts[i].t;
                float nextV = i < pts.Length - 1 ? pts[i + 1].v : pts[i].v;
                float dt = nextT - prevT;
                float slope = dt > 1e-4f ? (nextV - prevV) / dt : 0f;
                if (i == 0 || i == pts.Length - 1 || (pts[i].v - prevV) * (nextV - pts[i].v) <= 0f)
                    slope = 0f;
                Keyframe k = curve[i];
                k.inTangent = slope;
                k.outTangent = slope;
                curve.MoveKey(i, k);
            }
            return curve;
        }

        private static Texture2D GenerateProfileLUT()
        {
            const int width = 64;
            const int height = 256;
            var pixels = new Color32[width * height];

            ProfileCoverageKey[] keys =
            {
                new ProfileCoverageKey
                {
                    Pos = 0.000f, HeightMult = 0.480f,
                    Taper = MakeSmoothProfileCurve((0.000f, 0.930f), (0.050f, 0.930f), (0.220f, 0.840f), (0.450f, 0.720f), (0.670f, 0.520f), (0.840f, 0.240f), (0.999f, 0.000f), (1.000f, 0.000f)),
                    Extinction = MakeSmoothProfileCurve((0.000f, 0.000f), (0.055f, 0.125f), (0.150f, 0.150f), (0.780f, 0.135f), (1.000f, 0.000f)),
                    Erosion = MakeSmoothProfileCurve((0.000f, 0.340f), (0.220f, 0.620f), (0.500f, 1.000f), (1.000f, 1.000f))
                },
                new ProfileCoverageKey
                {
                    Pos = 0.229f, HeightMult = 0.680f,
                    Taper = MakeSmoothProfileCurve((0.000f, 0.945f), (0.050f, 0.945f), (0.220f, 0.860f), (0.450f, 0.750f), (0.670f, 0.555f), (0.840f, 0.260f), (0.999f, 0.000f), (1.000f, 0.000f)),
                    Extinction = MakeSmoothProfileCurve((0.000f, 0.000f), (0.065f, 0.175f), (0.180f, 0.300f), (0.790f, 0.295f), (1.000f, 0.000f)),
                    Erosion = MakeSmoothProfileCurve((0.000f, 0.340f), (0.220f, 0.600f), (0.500f, 1.000f), (1.000f, 1.000f))
                },
                new ProfileCoverageKey
                {
                    Pos = 0.450f, HeightMult = 1.000f,
                    Taper = MakeSmoothProfileCurve((0.000f, 0.955f), (0.045f, 0.955f), (0.210f, 0.870f), (0.440f, 0.760f), (0.660f, 0.565f), (0.840f, 0.265f), (0.999f, 0.000f), (1.000f, 0.000f)),
                    Extinction = MakeSmoothProfileCurve((0.000f, 0.000f), (0.065f, 0.225f), (0.175f, 0.435f), (0.300f, 0.500f), (0.800f, 0.485f), (1.000f, 0.000f)),
                    Erosion = MakeSmoothProfileCurve((0.000f, 0.340f), (0.220f, 0.580f), (0.480f, 1.000f), (1.000f, 1.000f))
                },
                new ProfileCoverageKey
                {
                    Pos = 0.726f, HeightMult = 1.000f,
                    Taper = MakeSmoothProfileCurve((0.000f, 0.980f), (0.080f, 0.980f), (0.420f, 0.940f), (0.720f, 0.720f), (0.885f, 0.320f), (0.999f, 0.000f), (1.000f, 0.000f)),
                    Extinction = MakeSmoothProfileCurve((0.000f, 0.000f), (0.065f, 0.380f), (0.240f, 0.580f), (0.760f, 0.260f), (0.940f, 0.000f), (1.000f, 0.000f)),
                    Erosion = MakeSmoothProfileCurve((0.000f, 0.180f), (0.200f, 0.380f), (0.820f, 0.680f), (1.000f, 0.680f))
                },
                new ProfileCoverageKey
                {
                    Pos = 1.000f, HeightMult = 1.000f,
                    Taper = MakeSmoothProfileCurve((0.000f, 1.000f), (0.582f, 1.000f), (0.816f, 0.800f), (0.996f, 0.631f), (1.000f, 0.000f)),
                    Extinction = MakeSmoothProfileCurve((0.000f, 0.000f), (0.251f, 0.549f), (0.816f, 0.212f), (0.946f, 0.000f), (1.000f, 0.000f)),
                    Erosion = MakeSmoothProfileCurve((0.000f, 0.000f), (0.094f, 0.000f), (0.826f, 0.700f), (1.000f, 0.700f))
                }
            };

            for (int x = 0; x < width; ++x)
            {
                float u = x / (float)(width - 1);
                ProfileCoverageKey k0 = keys[0];
                ProfileCoverageKey k1 = keys[keys.Length - 1];
                float alpha = 0f;

                if (u <= k0.Pos) k1 = k0;
                else if (u >= k1.Pos) k0 = k1;
                else
                {
                    for (int i = 0; i < keys.Length - 1; ++i)
                    {
                        if (u >= keys[i].Pos && u <= keys[i + 1].Pos)
                        {
                            k0 = keys[i];
                            k1 = keys[i + 1];
                            float t = Mathf.Clamp01((u - k0.Pos) / Mathf.Max(k1.Pos - k0.Pos, 1e-4f));
                            alpha = t * t * (3f - 2f * t);
                            break;
                        }
                    }
                }

                float heightMult = Mathf.Clamp(Mathf.Lerp(k0.HeightMult, k1.HeightMult, alpha), 0.15f, 1.0f);
                for (int y = 0; y < height; ++y)
                {
                    float h = y / (float)(height - 1);
                    float hLocal = h / heightMult;
                    float widthR = 0f, densityG = 0f, erosionB = 1f;
                    if (hLocal <= 1.0f)
                    {
                        widthR = Mathf.Lerp(k0.Taper.Evaluate(hLocal), k1.Taper.Evaluate(hLocal), alpha);
                        densityG = Mathf.Lerp(k0.Extinction.Evaluate(hLocal), k1.Extinction.Evaluate(hLocal), alpha);
                        erosionB = Mathf.Lerp(k0.Erosion.Evaluate(hLocal), k1.Erosion.Evaluate(hLocal), alpha);
                    }
                    pixels[y * width + x] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(widthR) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(densityG) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(erosionB) * 255f),
                        255);
                }
            }

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = "CloudLite_ProfileLUT",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D RenderPassToHalfTexture(Material bakerMat, int passIndex, int width, int height, string name)
        {
            var rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                useMipMap = false,
                autoGenerateMips = false
            };
            rt.Create();

            RenderTexture prev = RenderTexture.active;
            try
            {
                Graphics.Blit(Texture2D.whiteTexture, rt, bakerMat, passIndex);
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true)
                {
                    name = name,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 0
                };
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                tex.Apply(false, false);
                return tex;
            }
            finally
            {
                RenderTexture.active = prev;
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        private static void SetKeyword(Material mat, string keyword, bool enabled)
        {
            if (enabled) mat.EnableKeyword(keyword);
            else mat.DisableKeyword(keyword);
        }

        private static T SaveAsset<T>(T generated, string assetPath) where T : Object
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, assetPath);
                return generated;
            }
            EditorUtility.CopySerialized(generated, existing);
            Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        public static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; ++i)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
