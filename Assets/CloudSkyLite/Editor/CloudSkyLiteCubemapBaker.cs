using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CloudSkyLite.Editor
{
    /// <summary>
    /// 一键离线烘焙静态 HDR 天空盒（面向 Quest 安卓一体机 / 极致省电世界）：
    /// 将当前 CloudSkyLite 2.5D 天空（含当前时刻、云量、手绘云分布、蓝调、极光、星河与双彩虹）
    /// 烘焙为 2:1 Equirectangular HDR .exr 全景图，自动导入为 Unity TextureCube，
    /// 并生成开箱即用的 Skybox/Cubemap 极速零脚本材质（移动端与 PC 全平台通用）。
    /// </summary>
    public static class CloudSkyLiteCubemapBaker
    {
        public const string DefaultCubemapOutputRoot = CloudSkyLiteBaker.PublishRoot + "/BakedHDR";

        public sealed class CubemapBakeResult
        {
            public string ExrAssetPath;
            public string SkyboxMaterialPath;
            public Cubemap BakedCubemap;
            public Material BakedSkyboxMaterial;
        }

        /// <summary>
        /// 离线烘焙当前 CloudSkyLite 材质为静态 HDR Cubemap (.exr) 与标准 Skybox/Cubemap 材质。
        /// </summary>
        /// <param name="sourceSkyMat">要烘焙的 CloudSkyLite 天空材质</param>
        /// <param name="faceResolution">单面分辨率（推荐 512=Quest 超轻 / 1024=高清通用 / 2048=PC 旗舰）</param>
        /// <param name="includeAcesTonemap">true=保留 ACES 色调映射直出即所见（适合无后处理 Quest 世界）；false=输出线性 HDR 供 Bloom 后处理使用</param>
        /// <param name="exrAssetPath">可选自定义输出路径（Assets/.../*.exr）</param>
        public static CubemapBakeResult BakeStaticHdrSkybox(
            Material sourceSkyMat,
            int faceResolution = 1024,
            bool includeAcesTonemap = true,
            string exrAssetPath = null)
        {
            if (sourceSkyMat == null)
                throw new ArgumentNullException(nameof(sourceSkyMat));

            faceResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(faceResolution), 256, 2048);
            int eqWidth = faceResolution * 2;
            int eqHeight = faceResolution;

            if (string.IsNullOrEmpty(exrAssetPath))
            {
                CloudSkyLiteBaker.EnsureFolder(DefaultCubemapOutputRoot);
                string baseName = string.IsNullOrWhiteSpace(sourceSkyMat.name) ? "CloudSkyLite" : sourceSkyMat.name;
                string suffix = includeAcesTonemap ? "ACES" : "LinearHDR";
                exrAssetPath = $"{DefaultCubemapOutputRoot}/{baseName}_{faceResolution}_{suffix}.exr";
            }
            else
            {
                string dir = Path.GetDirectoryName(exrAssetPath)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(dir))
                    CloudSkyLiteBaker.EnsureFolder(dir);
            }

            string matAssetPath = Path.ChangeExtension(exrAssetPath, null) + "_StaticSkybox.mat";

            Material prevSkybox = RenderSettings.skybox;
            Material tempMat = new Material(sourceSkyMat) { hideFlags = HideFlags.HideAndDontSave };
            // Set tone mapping mode according to bake option and freeze cloud animation time cleanly for seamless 6-face seam alignment!
            if (tempMat.HasProperty("_ToneMap"))
                tempMat.SetFloat("_ToneMap", includeAcesTonemap ? 1f : 0f);
            if (tempMat.HasProperty("_CloudTime"))
            {
                float curT = tempMat.GetFloat("_CloudTime");
                tempMat.SetFloat("_CloudTime", curT < 0f ? 0f : curT);
            }
            // Lock exact world sun direction so cullingMask=0 during RenderToCubemap never loses _WorldSpaceLightPos0!
            if (tempMat.HasProperty("_SunControlMode") && Mathf.RoundToInt(tempMat.GetFloat("_SunControlMode")) == 1)
            {
                Light sun = RenderSettings.sun;
                if (sun != null)
                {
                    tempMat.SetVector("_SunDirection", -sun.transform.forward);
                    tempMat.SetFloat("_SunControlMode", 0f);
                }
            }
            CloudSkyLiteBaker.SyncKeywords(tempMat);

            RenderTexture cubeRT = null;
            RenderTexture eqRT = null;
            Texture2D hdrTex = null;
            GameObject camObj = null;
            RenderTexture prevActive = RenderTexture.active;

            try
            {
                EditorUtility.DisplayProgressBar("CloudSkyLite HDR Cubemap Baker",
                    CloudSkyLiteLoc.Tr($"正在渲染 6 面体天空 ({faceResolution}×{faceResolution})...",
                        $"6面キューブマップを描画中 ({faceResolution}×{faceResolution})...",
                        $"Rendering 6-face sky cubemap ({faceResolution}x{faceResolution})..."), 0.25f);

                RenderSettings.skybox = tempMat;

                camObj = new GameObject("__CloudSkyLite_CubemapBakeCam") { hideFlags = HideFlags.HideAndDontSave };
                camObj.transform.position = new Vector3(0f, 2.2f, 0f);
                camObj.transform.rotation = Quaternion.identity;
                Camera cam = camObj.AddComponent<Camera>();
                cam.enabled = false;
                cam.cullingMask = 0; // Skybox only — excludes all scene geometry!
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 100f;

                cubeRT = new RenderTexture(faceResolution, faceResolution, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                {
                    dimension = UnityEngine.Rendering.TextureDimension.Cube,
                    useMipMap = false,
                    autoGenerateMips = false,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                cubeRT.Create();

                bool ok = cam.RenderToCubemap(cubeRT, 63, Camera.MonoOrStereoscopicEye.Mono);
                if (!ok)
                    throw new InvalidOperationException("Camera.RenderToCubemap failed on current graphics device.");

                EditorUtility.DisplayProgressBar("CloudSkyLite HDR Cubemap Baker",
                    CloudSkyLiteLoc.Tr("正在投影并压缩写入 HDR EXR 全景图...",
                        "EXR パノラマへ変換・保存中...",
                        "Converting to Equirectangular HDR EXR..."), 0.65f);

                eqRT = new RenderTexture(eqWidth, eqHeight, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                {
                    useMipMap = false,
                    autoGenerateMips = false,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                eqRT.Create();
                cubeRT.ConvertToEquirect(eqRT, Camera.MonoOrStereoscopicEye.Mono);

                RenderTexture.active = eqRT;
                hdrTex = new Texture2D(eqWidth, eqHeight, TextureFormat.RGBAHalf, false, true);
                hdrTex.ReadPixels(new Rect(0, 0, eqWidth, eqHeight), 0, 0, false);
                hdrTex.Apply(false, false);

                byte[] exrBytes = hdrTex.EncodeToEXR(Texture2D.EXRFlags.CompressZIP);
                string fullExrPath = Path.GetFullPath(exrAssetPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullExrPath));
                File.WriteAllBytes(fullExrPath, exrBytes);

                EditorUtility.DisplayProgressBar("CloudSkyLite HDR Cubemap Baker",
                    CloudSkyLiteLoc.Tr("正在配置 Unity Cubemap 与 Quest/PC 通用材质...",
                        "CubemapインポートとSkyboxマテリアル生成中...",
                        "Importing Cubemap & creating Skybox/Cubemap material..."), 0.85f);

                AssetDatabase.ImportAsset(exrAssetPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(exrAssetPath) as TextureImporter;
                if (importer != null)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.textureShape = TextureImporterShape.TextureCube;
                    importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                    importer.sRGBTexture = false;
                    importer.mipmapEnabled = true;
                    importer.filterMode = FilterMode.Trilinear;
                    importer.anisoLevel = 0;
                    importer.maxTextureSize = Mathf.Max(faceResolution, 512);
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                }

                Cubemap bakedCube = AssetDatabase.LoadAssetAtPath<Cubemap>(exrAssetPath);
                Shader cubeShader = Shader.Find("Skybox/Cubemap");
                Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
                if (skyMat == null)
                {
                    skyMat = new Material(cubeShader) { name = Path.GetFileNameWithoutExtension(matAssetPath) };
                    AssetDatabase.CreateAsset(skyMat, matAssetPath);
                }
                else
                {
                    skyMat.shader = cubeShader;
                }

                if (bakedCube != null)
                    skyMat.SetTexture("_Tex", bakedCube);
                skyMat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 1f));
                skyMat.SetFloat("_Exposure", 1.0f);
                skyMat.SetFloat("_Rotation", 0f);
                EditorUtility.SetDirty(skyMat);
                AssetDatabase.SaveAssets();

                Debug.Log($"[CloudSkyLite Cubemap] Baked static HDR skybox ({faceResolution}px) -> {exrAssetPath} & {matAssetPath}");
                return new CubemapBakeResult
                {
                    ExrAssetPath = exrAssetPath,
                    SkyboxMaterialPath = matAssetPath,
                    BakedCubemap = bakedCube,
                    BakedSkyboxMaterial = skyMat
                };
            }
            finally
            {
                RenderTexture.active = prevActive;
                RenderSettings.skybox = prevSkybox;
                if (camObj != null) Object.DestroyImmediate(camObj);
                if (hdrTex != null) Object.DestroyImmediate(hdrTex);
                if (eqRT != null) { eqRT.Release(); Object.DestroyImmediate(eqRT); }
                if (cubeRT != null) { cubeRT.Release(); Object.DestroyImmediate(cubeRT); }
                if (tempMat != null) Object.DestroyImmediate(tempMat);
                if (sourceSkyMat != null && CloudSkyLiteBaker.IsGroundCloudShadowEnabled())
                    CloudSkyLiteBaker.SyncGroundCloudShadowCookie(sourceSkyMat);
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
