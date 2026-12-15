using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CloudSkyLite.Editor
{
    /// <summary>
    /// CloudSkyLite 天空材质检视面板（圆角深色主题 + 中/日/英三语 + 常用分组与底层完整属性双视图）。
    /// </summary>
    public sealed class CloudSkyLiteMaterialEditor : ShaderGUI
    {
        private bool foldAtmosphere = true;
        private bool foldClouds = true;
        private bool foldCloudLighting = true;
        private bool foldCelestial = false;
        private bool foldRainbow = false;
        private bool foldRawProperties = false;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            Material mat = materialEditor.target as Material;
            if (mat == null)
                return;

            bool texReady = CloudSkyLiteBaker.AreGeneratedAssetsReady(mat);
            CloudSkyLiteGuiStyle.DrawBrandHeader(
                CloudSkyLiteLoc.Tr("24h 光谱大气与 2.5D 真三维翻页积云材质", "24hスペクトル大気・2.5D積雲マテリアル", "24h Spectral Sky & 2.5D Cumulus Material"),
                texReady
                    ? CloudSkyLiteLoc.Tr("2.5D 轻享版", "2.5D Lite", "2.5D Lite")
                    : CloudSkyLiteLoc.Tr("待绑定贴图", "テクスチャ未設定", "Needs Textures"),
                texReady ? CloudSkyLiteGuiStyle.AccentPrimary : CloudSkyLiteGuiStyle.AccentWarn,
                "Skybox");

            if (GraphicsSettings.currentRenderPipeline != null)
            {
                EditorGUILayout.HelpBox(
                    CloudSkyLiteLoc.Tr("CloudSkyLite 需要 Built-in Render Pipeline (BIRP)。",
                        "CloudSkyLite には Built-in Render Pipeline (BIRP) が必要です。",
                        "CloudSkyLite requires the Built-in Render Pipeline (BIRP)."),
                    MessageType.Error);
            }

            if (!texReady)
            {
                EditorGUILayout.HelpBox(
                    CloudSkyLiteLoc.Tr("当前材质缺少 2.5D 云图集或 24h 光谱查表，点击下方按钮一键初始化。",
                        "内蔵テクスチャまたはLUTが未設定です。下のボタンで生成してください。",
                        "Missing 2.5D cloud textures or 24h sky LUTs. Click below to initialize."),
                    MessageType.Warning);
                if (CloudSkyLiteGuiStyle.DrawAccentButton(
                    CloudSkyLiteLoc.Tr("一键生成并绑定 2.5D 贴图 (~1秒)", "内蔵テクスチャを生成・適用", "Generate & Bind 2.5D Textures"),
                    CloudSkyLiteGuiStyle.AccentGold, 26f))
                {
                    CloudSkyLiteAssets assets = CloudSkyLiteBaker.LoadExistingOrBake(mat);
                    CloudSkyLiteBaker.BindAssetsToMaterial(mat, assets, true);
                    CloudSkyLiteBaker.SyncKeywords(mat);
                    EditorUtility.SetDirty(mat);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (CloudSkyLiteGuiStyle.DrawAccentButton(
                    CloudSkyLiteLoc.Tr("打开 Studio 工作台", "Studio を開く", "Open Studio"),
                    CloudSkyLiteGuiStyle.AccentPrimary, 28f))
                {
                    CloudSkyLiteStudioWindow.OpenWindow();
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(
                    CloudSkyLiteLoc.Content("🗺 缩放云图(M)", "🗺 スカイマップ", "🗺 Sky Map"), 28f, 108f))
                {
                    CloudSkyLiteMapWindow.OpenOrFocus(mat);
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(
                    CloudSkyLiteLoc.Content("2.5D 贴图工坊", "テクスチャ工房", "Texture Lab"), 28f, 96f))
                {
                    CloudSkyLiteStudioWindow.OpenTextureLabTab();
                }
            }
            GUILayout.Space(4f);

            float prevTimeOfDay = mat.HasProperty("_TimeOfDay") ? mat.GetFloat("_TimeOfDay") : -1f;
            EditorGUI.BeginChangeCheck();

            if (CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("24h 日夜、物理光谱大气与蓝调曝光", "24h昼夜・物理大気・露出", "24h Sun, Atmosphere & Blue Hour"),
                CloudSkyLiteGuiStyle.AccentGold, ref foldAtmosphere))
            {
                DrawProp(materialEditor, properties, "_SunControlMode", CloudSkyLiteLoc.Tr("太阳驱动模式", "太陽制御モード", "Sun Drive Mode"));
                DrawProp(materialEditor, properties, "_TimeOfDay", CloudSkyLiteLoc.Tr("时刻 (0..24h)", "時刻 (0..24h)", "Time Of Day (0..24h)"));
                DrawProp(materialEditor, properties, "_SunColor", CloudSkyLiteLoc.Tr("太阳光色", "太陽カラー", "Sun Color"));
                DrawProp(materialEditor, properties, "_SunIntensity", CloudSkyLiteLoc.Tr("太阳光强", "太陽強度", "Solar Intensity"));
                DrawProp(materialEditor, properties, "_Exposure", CloudSkyLiteLoc.Tr("基础曝光", "ベース露出", "Base Exposure"));
                DrawProp(materialEditor, properties, "_TwilightAutoExposure", CloudSkyLiteLoc.Tr("晨昏自动曝光补偿", "薄明自動露出", "Twilight Auto Exposure"));
                DrawProp(materialEditor, properties, "_TwilightBlueClarity", CloudSkyLiteLoc.Tr("蓝调时刻宝石蓝通透度", "ブルーアワー透明度", "Blue Hour Clarity"));
                DrawProp(materialEditor, properties, "_ToneMap", CloudSkyLiteLoc.Tr("ACES 色调映射", "ACESトーンマップ", "ACES Tone Mapping"));
                CloudSkyLiteGuiStyle.EndFoldoutCard();
            }

            if (CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("2.5D 主云层、局部手绘与 2D 高云", "2.5Dメイン雲・手描き・高層雲", "2.5D Clouds, Paint & High Clouds"),
                CloudSkyLiteGuiStyle.AccentSky, ref foldClouds))
            {
                DrawProp(materialEditor, properties, "_CloudCoverage", CloudSkyLiteLoc.Tr("总云量 (0~10)", "総雲量 (0~10)", "Cloud Coverage (0..10)"));
                DrawProp(materialEditor, properties, "_CloudSkyExplicitPrecip", CloudSkyLiteLoc.Tr("独立设置雨雪量", "雨雪量を個別指定", "Use Explicit Rain and Snow"));
                if (mat.HasProperty("_CloudSkyExplicitPrecip") && mat.GetFloat("_CloudSkyExplicitPrecip") > 0.5f)
                {
                    DrawProp(materialEditor, properties, "_CloudSkyRain", CloudSkyLiteLoc.Tr("雨量", "雨量", "Rain Intensity"));
                    DrawProp(materialEditor, properties, "_CloudSkySnow", CloudSkyLiteLoc.Tr("雪量", "降雪量", "Snow Intensity"));
                }
                DrawProp(materialEditor, properties, "_CloudSteps", CloudSkyLiteLoc.Tr("壳层步数", "サンプルステップ数", "2.5D Shell Steps"));
                DrawProp(materialEditor, properties, "_CloudBase", CloudSkyLiteLoc.Tr("云底高度 (m)", "雲底高度 (m)", "Cloud Base (m)"));
                DrawProp(materialEditor, properties, "_CloudThickness", CloudSkyLiteLoc.Tr("云层厚度 (m)", "雲層の厚さ (m)", "Cloud Thickness (m)"));
                DrawProp(materialEditor, properties, "_DetailStrength", CloudSkyLiteLoc.Tr("三维花菜雕刻", "3Dカリフラワー彫刻", "3D Detail Carving"));
                DrawProp(materialEditor, properties, "_Wind", CloudSkyLiteLoc.Tr("风向 XZ 与风速 (m/s)", "風ベクトル", "Wind Vector"));
                DrawProp(materialEditor, properties, "_UseCloudPaint", CloudSkyLiteLoc.Tr("启用局部手绘云分布", "手描き雲マップ有効化", "Enable Local Cloud Paint"));
                if (mat.HasProperty("_UseCloudPaint") && mat.GetFloat("_UseCloudPaint") > 0.5f)
                {
                    DrawProp(materialEditor, properties, "_CloudPaintProjection", CloudSkyLiteLoc.Tr("画板映射模式", "マップ投影モード", "Paint Mapping Mode"));
                    DrawProp(materialEditor, properties, "_CloudPaintFeather", CloudSkyLiteLoc.Tr("云边自然碎化羽化", "雲縁の自然なほつれ", "Natural Edge Breakup"));
                    DrawProp(materialEditor, properties, "_CloudPaintParams", CloudSkyLiteLoc.Tr("中心XZ · 范围(m) · 权重", "中心XZ・範囲・強度", "Center XZ, Span (m), Opacity"));
                }
                DrawProp(materialEditor, properties, "_HighClouds", CloudSkyLiteLoc.Tr("开启 2D 高空薄云", "2D高層雲を有効化", "Enable 2D High Clouds"));
                DrawProp(materialEditor, properties, "_HighCloudCoverage", CloudSkyLiteLoc.Tr("高云覆盖率", "高層雲カバー率", "High Cloud Coverage"));
                DrawProp(materialEditor, properties, "_HighCloudOpacity", CloudSkyLiteLoc.Tr("高云不透明度", "高層雲の濃さ", "High Cloud Opacity"));
                DrawProp(materialEditor, properties, "_MirrorQuality", CloudSkyLiteLoc.Tr("VRChat 镜子画质", "VRChatミラー品質", "VRChat Mirror Quality"));
                CloudSkyLiteGuiStyle.EndFoldoutCard();
            }

            if (CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("云层日夜受光与远景透视", "雲の昼夜ライティング", "Cloud Lighting & Aerial Haze"),
                CloudSkyLiteGuiStyle.AccentTeal, ref foldCloudLighting))
            {
                DrawProp(materialEditor, properties, "_CloudTint", CloudSkyLiteLoc.Tr("云体染色", "雲のカラー", "Cloud Albedo Tint"));
                DrawProp(materialEditor, properties, "_SkyBlueShadowTint", CloudSkyLiteLoc.Tr("云腹天青阴影", "雲底の青空影", "Sky-Blue Belly Shadow"));
                DrawProp(materialEditor, properties, "_PhiFwdIntensity", CloudSkyLiteLoc.Tr("云内散射通透感", "内部拡散グロー", "Internal Diffusion Glow"));
                DrawProp(materialEditor, properties, "_AmbientIntensity", CloudSkyLiteLoc.Tr("天空环境光强度", "環境ライト強度", "Sky Ambient Intensity"));
                DrawProp(materialEditor, properties, "_SunCloudIntensity", CloudSkyLiteLoc.Tr("太阳照云倍率", "太陽の雲照射", "Sun Cloud Intensity"));
                DrawProp(materialEditor, properties, "_MoonCloudIntensity", CloudSkyLiteLoc.Tr("月光照云倍率", "月光の雲照射", "Moon Cloud Intensity"));
                DrawProp(materialEditor, properties, "_AerialPerspective", CloudSkyLiteLoc.Tr("远景空气透视", "遠景の空気遠近感", "Horizon Aerial Haze"));
                CloudSkyLiteGuiStyle.EndFoldoutCard();
            }

            if (CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("月亮、星空、银河与极光", "月・星空・天の川・オーロラ", "Moon, Stars, Galaxy & Aurora"),
                CloudSkyLiteGuiStyle.AccentNight, ref foldCelestial))
            {
                DrawProp(materialEditor, properties, "_MoonEnabled", CloudSkyLiteLoc.Tr("启用月亮", "月を表示", "Enable Moon"));
                DrawProp(materialEditor, properties, "_MoonIntensity", CloudSkyLiteLoc.Tr("月光夜空强度", "月光の夜空照明", "Moon Sky Intensity"));
                DrawProp(materialEditor, properties, "_LunarCoronaStrength", CloudSkyLiteLoc.Tr("月华彩环强度", "月光冠の強度", "Lunar Corona Glow"));
                DrawProp(materialEditor, properties, "_StarsEnabled", CloudSkyLiteLoc.Tr("启用星空", "星空を表示", "Enable Stars"));
                DrawProp(materialEditor, properties, "_StarIntensity", CloudSkyLiteLoc.Tr("星光亮度", "星の明るさ", "Star Brightness"));
                DrawProp(materialEditor, properties, "_GalaxyEnabled", CloudSkyLiteLoc.Tr("启用银河", "天の川を表示", "Enable Milky Way"));
                DrawProp(materialEditor, properties, "_GalaxyIntensity", CloudSkyLiteLoc.Tr("银河亮度", "天の川の明るさ", "Milky Way Brightness"));
                DrawProp(materialEditor, properties, "_AuroraEnabled", CloudSkyLiteLoc.Tr("启用夜空极光", "オーロラを表示", "Enable Aurora"));
                DrawProp(materialEditor, properties, "_AuroraIntensity", CloudSkyLiteLoc.Tr("极光亮度", "オーロラの明るさ", "Aurora Intensity"));
                CloudSkyLiteGuiStyle.EndFoldoutCard();
            }

            if (CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("白天零贴图物理双彩虹", "物理二重虹 (0テクスチャ)", "Physical Double Rainbow"),
                CloudSkyLiteGuiStyle.AccentStorm, ref foldRainbow))
            {
                DrawProp(materialEditor, properties, "_RainbowEnabled", CloudSkyLiteLoc.Tr("启用双彩虹", "二重虹を表示", "Enable Rainbow"));
                DrawProp(materialEditor, properties, "_RainbowIntensity", CloudSkyLiteLoc.Tr("主虹强度 (41°)", "主虹の明るさ", "Primary Rainbow (41°)"));
                DrawProp(materialEditor, properties, "_SecondaryRainbowIntensity", CloudSkyLiteLoc.Tr("副霓强度 (52°)", "副虹の明るさ", "Secondary Rainbow (52°)"));
                DrawProp(materialEditor, properties, "_RainbowWidth", CloudSkyLiteLoc.Tr("光谱带宽", "虹の帯幅", "Band Width"));
                CloudSkyLiteGuiStyle.EndFoldoutCard();
            }

            if (CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("底层全部 Shader 属性与贴图槽", "全シェーダープロパティ・テクスチャ枠", "All Raw Shader Properties"),
                CloudSkyLiteGuiStyle.AccentTeal, ref foldRawProperties, "Advanced"))
            {
                base.OnGUI(materialEditor, properties);
                CloudSkyLiteGuiStyle.EndFoldoutCard();
            }

            if (EditorGUI.EndChangeCheck())
            {
                bool timeChanged = mat.HasProperty("_TimeOfDay") && Mathf.Abs(mat.GetFloat("_TimeOfDay") - prevTimeOfDay) > 1e-4f;
                foreach (Object t in materialEditor.targets)
                {
                    Material m = t as Material;
                    if (m != null)
                    {
                        if (m.HasProperty("_UseCloudPaint") && m.GetFloat("_UseCloudPaint") > 0.5f)
                            CloudSkyLiteBaker.EnsureCloudPaintTexture(m);
                        CloudSkyLiteBaker.SyncKeywords(m);
                        if (timeChanged && m == mat)
                            CloudSkyLiteBaker.SyncSceneLightingForTime(m, m.GetFloat("_TimeOfDay"));
                        else if (m == mat)
                            CloudSkyLiteBaker.SyncGroundCloudShadowCookie(m);
                        EditorUtility.SetDirty(m);
                    }
                }
            }

            CloudSkyLiteGuiStyle.BeginCard(
                CloudSkyLiteLoc.Tr("场景快捷操作", "シーンクイック操作", "Scene Quick Actions"),
                CloudSkyLiteGuiStyle.AccentEmerald, "Skybox");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (CloudSkyLiteGuiStyle.DrawAccentButton(
                    CloudSkyLiteLoc.Tr("重建 24h 大气查表", "24h大気LUTを再構築", "Rebuild 24h Sky LUTs"),
                    CloudSkyLiteGuiStyle.AccentPrimary, 26f))
                {
                    CloudSkyLiteBaker.RebakeAtmosphereForMaterial(mat);
                }
                if (CloudSkyLiteGuiStyle.DrawAccentButton(
                    CloudSkyLiteLoc.Tr("设为当前场景 Skybox", "シーンのSkyboxに設定", "Set as Scene Skybox"),
                    CloudSkyLiteGuiStyle.AccentEmerald, 26f))
                {
                    RenderSettings.skybox = mat;
                    CloudSkyLiteBaker.SyncSceneLightingForTime(mat, mat.GetFloat("_TimeOfDay"));
                    EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                }
            }
            CloudSkyLiteGuiStyle.EndCard();
        }

        private static void DrawProp(MaterialEditor editor, MaterialProperty[] props, string name, string label)
        {
            MaterialProperty p = FindProperty(name, props, false);
            if (p != null)
                editor.ShaderProperty(p, label);
        }
    }
}
