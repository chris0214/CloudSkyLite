using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CloudSkyLite.Editor
{
    /// <summary>
    /// CloudSkyLite Studio 主工作台：
    /// 1:1 延续原版 CloudSky Studio 的圆角深色极简界面、中/日/英三语实时切换、6 套程序化视觉预设卡、
    /// 常驻双主控条、自适应双列网格、实时参数搜索、24h 日月轨迹曲线、俯视手绘云图画板与 VRChat 零脚本一键发布。
    /// </summary>
    public sealed class CloudSkyLiteStudioWindow : EditorWindow
    {
        private const string ExpertModeKey = "CloudSkyLite.Studio.ExpertMode";

        [SerializeField] private Material targetMaterial;
        [SerializeField] private int tab = 0; // 0:全部 1:云层与手绘 2:大气与日夜 3:星夜与极光 4:彩虹光学 5:烘焙与发布
        [SerializeField] private int publishSubTab = 0;
        [SerializeField] private int selectedPresetIndex = 1;
        [SerializeField] private string searchQuery = "";
        [SerializeField] private Vector2 scrollPos;

        [SerializeField] private bool foldPrimaryClouds = true;
        [SerializeField] private bool foldCloudPaint = true;
        [SerializeField] private bool foldHighClouds = true;
        [SerializeField] private bool foldDayNightCycle = true;
        [SerializeField] private bool foldAtmosphere = true;
        [SerializeField] private bool foldCloudLighting = true;
        [SerializeField] private bool foldAurora = true;
        [SerializeField] private bool foldMoonAndStars = true;
        [SerializeField] private bool foldRainbow = true;

        [SerializeField] private int bakeResolution = CloudSkyLiteBaker.DefaultCloudTexSize;
        [SerializeField] private int bakeSeed = 1337;
        [SerializeField] private int labPreviewSlot = 1; // 0:Form 1:Detail3D 2:High 3:Profile 4:Sky24h
        [SerializeField] private int labChannelMode = 0; // 0:RGB 1:R 2:G 3:B 4:A
        [SerializeField] private int cubemapResolution = 1024;
        [SerializeField] private bool cubemapIncludeAces = true;
        [SerializeField] private Material lastBakedStaticSkybox;
        [SerializeField] private string lastBakedExrPath = "";
        private Texture2D labPreviewTex;
        private static GUIStyle s_footerRichMini;

        [SerializeField] private CloudSkyLiteMapController mapController = new CloudSkyLiteMapController();

        private bool solarPlaying;
        private bool cloudAnimPlaying;
        private float previewHoursPerSecond = 1.2f;
        private double previewAnimSeconds;
        private double lastEditorTick;
        private Material previousPublishedSkybox;
        private Vector3 lastTrackedSceneCamPos;
        private Quaternion lastTrackedSceneCamRot = Quaternion.identity;

        private static bool ExpertMode
        {
            get => EditorPrefs.GetBool(ExpertModeKey, false);
            set => EditorPrefs.SetBool(ExpertModeKey, value);
        }

        [MenuItem("Tools/CloudSkyLite/CloudSkyLite Studio", priority = -25)]
        public static void OpenWindow()
        {
            var win = GetWindow<CloudSkyLiteStudioWindow>();
            win.titleContent = new GUIContent("CloudSkyLite Studio");
            win.minSize = new Vector2(460f, 600f);
            win.TryBindCurrentSceneSkybox();
            win.Show();
        }

        public static void OpenTextureLabTab()
        {
            var win = GetWindow<CloudSkyLiteStudioWindow>();
            win.titleContent = new GUIContent("CloudSkyLite Studio");
            win.minSize = new Vector2(460f, 600f);
            win.TryBindCurrentSceneSkybox();
            win.tab = 5;
            win.publishSubTab = 1;
            win.Show();
        }

        [MenuItem("Tools/CloudSkyLite/Play or Pause Sky Animation %&p", priority = -15)]
        public static void ToggleSkyAnimationShortcut()
        {
            if (!HasOpenInstances<CloudSkyLiteStudioWindow>())
                return;
            var win = GetWindow<CloudSkyLiteStudioWindow>();
            win.SetCloudAnimPlayback(!win.cloudAnimPlaying);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("CloudSkyLite Studio");
            wantsMouseMove = true;
            lastEditorTick = EditorApplication.timeSinceStartup;
            EditorApplication.update += OnEditorUpdate;
            SceneView.duringSceneGui += OnSceneViewGui;
            Undo.undoRedoPerformed += OnUndoRedo;
            CloudSkyLiteBaker.OnCloudPaintChanged += OnExternalPaintChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            TryBindCurrentSceneSkybox();
        }

        private void OnDisable()
        {
            SetCloudAnimPlayback(false);
            solarPlaying = false;
            EditorApplication.update -= OnEditorUpdate;
            SceneView.duringSceneGui -= OnSceneViewGui;
            Undo.undoRedoPerformed -= OnUndoRedo;
            CloudSkyLiteBaker.OnCloudPaintChanged -= OnExternalPaintChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            mapController?.Dispose();
            if (labPreviewTex != null)
            {
                DestroyImmediate(labPreviewTex);
                labPreviewTex = null;
            }
        }

        private void OnUndoRedo()
        {
            mapController?.MarkDisplayDirty();
            if (HasValidMaterial)
                CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
            Repaint();
        }

        private void OnExternalPaintChanged(Texture2D paintTex, RectInt? dirtyRect)
        {
            if (targetMaterial != null && targetMaterial.HasProperty("_Cloud25DPaintTex")
                && targetMaterial.GetTexture("_Cloud25DPaintTex") == paintTex)
            {
                mapController?.MarkDisplayDirty();
                Repaint();
            }
        }

        private void OnSceneViewGui(SceneView sv)
        {
            if (sv == null || sv.camera == null)
                return;
            Transform ct = sv.camera.transform;
            if ((ct.position - lastTrackedSceneCamPos).sqrMagnitude > 0.04f
                || Quaternion.Angle(ct.rotation, lastTrackedSceneCamRot) > 0.12f)
            {
                lastTrackedSceneCamPos = ct.position;
                lastTrackedSceneCamRot = ct.rotation;
                Repaint();
            }
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                SetCloudAnimPlayback(false);
                solarPlaying = false;
            }
        }

        private void SetCloudAnimPlayback(bool play)
        {
            cloudAnimPlaying = play;
            lastEditorTick = EditorApplication.timeSinceStartup;
            if (targetMaterial != null && targetMaterial.HasProperty("_CloudTime"))
            {
                if (!play)
                {
                    targetMaterial.SetFloat("_CloudTime", -1f);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                }
            }
            SceneView.RepaintAll();
            Repaint();
        }

        private void OnEditorUpdate()
        {
            if ((!solarPlaying && !cloudAnimPlaying) || targetMaterial == null)
                return;

            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - lastEditorTick), 0f, 0.1f);
            lastEditorTick = now;
            if (dt <= 0f)
                return;

            if (solarPlaying)
            {
                float hour = Mathf.Repeat(targetMaterial.GetFloat("_TimeOfDay") + dt * previewHoursPerSecond, 24f);
                CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, hour);
            }
            if (cloudAnimPlaying && targetMaterial.HasProperty("_CloudTime"))
            {
                previewAnimSeconds += dt;
                targetMaterial.SetFloat("_CloudTime", (float)previewAnimSeconds);
                CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
            }

            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            Repaint();
        }

        private void TryBindCurrentSceneSkybox()
        {
            Material current = RenderSettings.skybox;
            if (current != null && current.shader != null && current.shader.name == CloudSkyLiteBaker.MainShaderName)
            {
                targetMaterial = current;
                return;
            }
            string scenePath = CloudSkyLiteBaker.GetScenePublishMaterialPath();
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(scenePath);
            if (existing != null && existing.shader != null && existing.shader.name == CloudSkyLiteBaker.MainShaderName)
            {
                targetMaterial = existing;
                return;
            }
            Material preset = AssetDatabase.LoadAssetAtPath<Material>(CloudSkyLiteBaker.Root + "/Presets/02_FairCumulus.mat");
            if (preset != null)
                targetMaterial = preset;
            UpgradeLegacyPaintSpanIfNeeded(targetMaterial);
        }

        private static void UpgradeLegacyPaintSpanIfNeeded(Material mat)
        {
            if (mat == null || !mat.HasProperty("_CloudPaintParams"))
                return;
            bool domeMode = !mat.HasProperty("_CloudPaintProjection") || mat.GetFloat("_CloudPaintProjection") < 0.5f;
            Vector4 p = mat.GetVector("_CloudPaintParams");
            if (domeMode && p.z <= 32001f)
            {
                p.z = CloudSkyLiteBaker.DefaultPaintSpanMeters;
                mat.SetVector("_CloudPaintParams", p);
                EditorUtility.SetDirty(mat);
            }
        }

        private bool HasValidMaterial =>
            targetMaterial != null && targetMaterial.shader != null && targetMaterial.shader.name == CloudSkyLiteBaker.MainShaderName;

        private bool HasSearch => !string.IsNullOrWhiteSpace(searchQuery);

        private bool MatchesSearch(string keywords)
        {
            if (!HasSearch)
                return true;
            return keywords.IndexOf(searchQuery.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnGUI()
        {
            // 按 M 键（不在搜索框/数字输入框输入时）像游戏一样一键弹出大号可缩放天穹云图窗口！
            if (Event.current.type == EventType.KeyDown
                && GUIUtility.keyboardControl == 0
                && Event.current.keyCode == KeyCode.M
                && !Event.current.control && !Event.current.command)
            {
                Event.current.Use();
                CloudSkyLiteMapWindow.OpenOrFocus(targetMaterial);
                return;
            }

            CloudSkyLiteGuiStyle.DrawCanvasBackground(new Rect(0f, 0f, position.width, position.height));

            bool isSceneSky = HasValidMaterial && RenderSettings.skybox == targetMaterial;
            string statusText = !HasValidMaterial
                ? CloudSkyLiteLoc.Tr("○ 待绑定材质", "○ マテリアル未選択", "○ Unbound")
                : (isSceneSky
                    ? CloudSkyLiteLoc.Tr("● 实时联动中 · 2.5D Lite (~8MB)", "● シーン連動中 · 2.5D Lite", "● Live Scene Sky · ~8MB")
                    : CloudSkyLiteLoc.Tr("○ 点击绑定到当前场景", "○ クリックでシーンへ適用", "○ Click to Apply to Scene"));

            Color statusCol = isSceneSky ? CloudSkyLiteGuiStyle.AccentEmerald : CloudSkyLiteGuiStyle.AccentWarn;

            // 1. 顶部品牌栏 + 实时状态胶囊 + 圆角搜索框 + [中|日|EN] 语言胶囊
            CloudSkyLiteGuiStyle.DrawStudioTopBar(
                "CloudSkyLite Studio",
                isSceneSky,
                statusText,
                statusCol,
                onClickStatus: !HasValidMaterial ? (Action)null : () =>
                {
                    RenderSettings.skybox = targetMaterial;
                    CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, targetMaterial.GetFloat("_TimeOfDay"));
                    EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                    SceneView.RepaintAll();
                },
                ref searchQuery,
                showSearch: HasValidMaterial);

            if (HasValidMaterial && position.width < 500f)
            {
                GUILayout.Space(4f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(8f);
                    Rect narrowSearch = GUILayoutUtility.GetRect(120f, 22f, GUILayout.ExpandWidth(true), GUILayout.Height(22f));
                    CloudSkyLiteGuiStyle.DrawRoundedSearchBox(narrowSearch, ref searchQuery);
                    GUILayout.Space(8f);
                }
            }

            // 2. 材质槽与快捷操作工具条
            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                DrawMaterialToolbar();
                GUILayout.Space(8f);
            }

            if (QualitySettings.activeColorSpace != ColorSpace.Linear)
            {
                GUILayout.Space(4f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(8f);
                    using (new EditorGUILayout.VerticalScope())
                    {
                        EditorGUILayout.HelpBox(CloudSkyLiteLoc.Tr(
                            "当前工程为 Gamma 色彩空间；物理光谱大气与蓝调曝光推荐在 Linear（线性空间）下渲染。",
                            "現在 Gamma 色空間です。物理大気とブルーアワーには Linear 色空間を推奨します。",
                            "Project is in Gamma color space. Linear color space is recommended for physical spectral sky."),
                            MessageType.Warning);
                        if (CloudSkyLiteGuiStyle.DrawAccentButton(
                            CloudSkyLiteLoc.Tr("一键切换为 Linear 线性空间", "Linear 色空間へ切替", "Switch to Linear Color Space"),
                            CloudSkyLiteGuiStyle.AccentWarn, 24f))
                        {
                            PlayerSettings.colorSpace = ColorSpace.Linear;
                        }
                    }
                    GUILayout.Space(8f);
                }
            }

            if (!HasValidMaterial)
            {
                GUILayout.Space(8f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(8f);
                    using (new EditorGUILayout.VerticalScope())
                    {
                        EditorGUILayout.HelpBox(CloudSkyLiteLoc.Tr(
                            "请选择一个 CloudSkyLite 天空材质 (.mat)，或点击下方按钮一键烘焙 2.5D 云图与 24h 光谱图集并应用到当前场景（总显存仅约 6~8 MB）。",
                            "CloudSkyLite マテリアルを選択するか、下のボタンで 2.5D テクスチャと 24h 大気LUTを一括生成してシーンに適用してください。",
                            "Select a CloudSkyLite material (.mat), or click below to one-click bake 2.5D textures & 24h sky LUTs and apply to the active scene."),
                            MessageType.Info);
                        if (CloudSkyLiteGuiStyle.DrawAccentButton(
                            CloudSkyLiteLoc.Tr("一键烘焙贴图并创建默认晴空积云材质", "標準積雲マテリアルを一括生成・適用", "One-Click Bake & Create Default Sky Material"),
                            CloudSkyLiteGuiStyle.AccentPrimary, 32f))
                        {
                            CloudSkyLiteAssets assets = CloudSkyLiteBaker.BakeAllAssets(bakeResolution, (uint)Mathf.Max(bakeSeed, 1), null);
                            targetMaterial = CloudSkyLiteBaker.CreateOrUpdateSceneMaterial(assets, null, null);
                            ApplyCorePreset(1);
                            RenderSettings.skybox = targetMaterial;
                            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                            AssetDatabase.SaveAssets();
                            SceneView.RepaintAll();
                        }
                    }
                    GUILayout.Space(8f);
                }
                return;
            }

            // 3. 6 套程序化缩略图核心预设卡片条
            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                DrawCorePresetStrip();
                GUILayout.Space(8f);
            }

            // 4. 圆角分段筛选导航 + [常用 | 专家] 模式胶囊
            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                int curTab = Mathf.Clamp(tab, 0, 5);
                int nextTab = CloudSkyLiteGuiStyle.DrawSegmentedPills(curTab, CloudSkyLiteLoc.FilterTabLabels(), 27f);
                if (nextTab != curTab)
                {
                    tab = nextTab;
                    scrollPos = Vector2.zero;
                }
                GUILayout.Space(6f);
                int curMode = ExpertMode ? 1 : 0;
                int nextMode = CloudSkyLiteGuiStyle.DrawSegmentedPills(curMode, CloudSkyLiteLoc.ModePillLabels(), 27f, 108f);
                if (nextMode != curMode)
                    ExpertMode = (nextMode == 1);
                GUILayout.Space(8f);
            }

            // 5. 常驻双主控滑杆卡（时刻 HH:MM + 总云量 0~10）
            if (tab != 5 || publishSubTab == 0)
            {
                GUILayout.Space(4f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(8f);
                    DrawMasterControlBar();
                    GUILayout.Space(8f);
                }
            }

            // 6. 主滚动参数区（宽窗自动双列卡片网格，窄窗自动单列堆叠）
            GUILayout.Space(2f);
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawMainContentArea();
                    GUILayout.Space(6f);
                }
                GUILayout.Space(8f);
            }
            EditorGUILayout.EndScrollView();

            // 7. 底部常驻 VRChat 零脚本就绪与一键发布栏
            DrawBottomVrchatFooter();
        }

        // =====================================================================
        // 顶栏下方材质工具条、6 预设卡片条与常驻双主控条
        // =====================================================================
        private void DrawMaterialToolbar()
        {
            Rect row = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
                CloudSkyLiteGuiStyle.DrawRoundedBox(row, CloudSkyLiteGuiStyle.CardBg, CloudSkyLiteGuiStyle.CardBorder, 7f, 1f);
            GUILayout.Space(5f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                float prevLW = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 54f;
                EditorGUI.BeginChangeCheck();
                Material nextMat = (Material)EditorGUILayout.ObjectField(
                    CloudSkyLiteLoc.Tr("材质", "材質", "Material"), targetMaterial, typeof(Material), false, GUILayout.MinWidth(130f));
                EditorGUIUtility.labelWidth = prevLW;
                if (EditorGUI.EndChangeCheck())
                {
                    SetCloudAnimPlayback(false);
                    targetMaterial = nextMat;
                }

                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("新建", "新規", "New",
                    "新建一套 CloudSkyLite 天空材质 (.mat)", "新規マテリアルを作成", "Create a new CloudSkyLite material"), 20f, 44f))
                {
                    CreateNewMaterialAsset();
                }

                using (new EditorGUI.DisabledScope(!HasValidMaterial))
                {
                    if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("另存", "複製", "Clone",
                        "将当前参数另存为新的材质预设 (.mat)", "別名でプリセット保存", "Save a copy as a new preset material"), 20f, 44f))
                    {
                        CloneCurrentMaterialAsset();
                    }

                    if (position.width >= 540f)
                    {
                        GUILayout.Space(4f);
                        if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("地面视角", "地上視点", "Ground View",
                            "将 Scene 视图相机移回地面观察点 (Y=2.2m)", "Sceneカメラを地上観察点へ移動", "Move Scene camera to ground observer"), 20f, 68f))
                        {
                            FocusGroundObserverView();
                        }
                        if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("应用到场景", "シーン適用", "Apply Sky",
                            "设为当前场景 Skybox 并同步平行光", "現在のシーンのSkyboxに設定", "Set as active scene Skybox"), 20f, 76f))
                        {
                            RenderSettings.skybox = targetMaterial;
                            CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, targetMaterial.GetFloat("_TimeOfDay"));
                            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                            SceneView.RepaintAll();
                        }
                    }
                }
                GUILayout.Space(8f);
            }
            GUILayout.Space(5f);
            EditorGUILayout.EndVertical();
        }

        private void DrawCorePresetStrip()
        {
            const int count = 6;
            float availW = Mathf.Max(320f, position.width - 16f);
            bool singleRow = availW >= 580f;
            int cols = singleRow ? 6 : 3;
            int rows = singleRow ? 1 : 2;
            const float gap = 6f;
            float cardW = (availW - gap * (cols - 1)) / cols;
            float cardH = singleRow ? 60f : 56f;

            for (int r = 0; r < rows; r++)
            {
                if (r > 0) GUILayout.Space(5f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int c = 0; c < cols; c++)
                    {
                        int idx = r * cols + c;
                        if (idx >= count) break;
                        if (c > 0) GUILayout.Space(gap);
                        Rect cardRect = GUILayoutUtility.GetRect(cardW, cardH, GUILayout.Width(cardW), GUILayout.Height(cardH));
                        if (CloudSkyLiteGuiStyle.DrawPresetCard(
                            cardRect,
                            idx,
                            CloudSkyLiteLoc.CorePresetTitle(idx),
                            CloudSkyLiteLoc.CorePresetSubtitle(idx),
                            selectedPresetIndex == idx))
                        {
                            ApplyCorePreset(idx);
                        }
                    }
                }
            }
        }

        private void DrawMasterControlBar()
        {
            Rect box = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
                CloudSkyLiteGuiStyle.DrawRoundedBox(box, CloudSkyLiteGuiStyle.CardBg, CloudSkyLiteGuiStyle.CardBorder, 7f, 1f);
            GUILayout.Space(6f);

            bool wide = position.width >= 760f;
            if (wide)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(10f);
                    using (new EditorGUILayout.HorizontalScope(GUILayout.Width((position.width - 52f) * 0.5f)))
                        DrawMasterTimeSliderInline();
                    GUILayout.Space(12f);
                    using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandWidth(true)))
                        DrawMasterCoverageSliderInline();
                    GUILayout.Space(10f);
                }
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(10f);
                    DrawMasterTimeSliderInline();
                    GUILayout.Space(10f);
                }
                GUILayout.Space(3f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(10f);
                    DrawMasterCoverageSliderInline();
                    GUILayout.Space(10f);
                }
            }

            GUILayout.Space(6f);
            EditorGUILayout.EndVertical();
        }

        private void DrawMasterTimeSliderInline()
        {
            float prevLW = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 88f;

            float hour = targetMaterial.GetFloat("_TimeOfDay");
            int hh = Mathf.FloorToInt(Mathf.Repeat(hour, 24f));
            int mm = Mathf.FloorToInt((hour - Mathf.Floor(hour)) * 60f);
            string timeLabel = CloudSkyLiteLoc.Tr("时刻 ", "時刻 ", "Time ") + $"{hh:00}:{mm:00}";

            EditorGUI.BeginChangeCheck();
            float nextHour = EditorGUILayout.Slider(timeLabel, hour, 0f, 24f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(targetMaterial, "Scrub CloudSkyLite Time");
                solarPlaying = false;
                selectedPresetIndex = -1;
                CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, nextHour);
                EditorUtility.SetDirty(targetMaterial);
                SceneView.RepaintAll();
            }

            if (CloudSkyLiteGuiStyle.DrawSecondaryButton(new GUIContent(solarPlaying ? "⏸" : "▶",
                CloudSkyLiteLoc.Tr("播放/暂停 24 小时昼夜循环预览", "24時間サイクルの再生/停止", "Play / Pause 24h day-night cycle")), 19f, 26f))
            {
                solarPlaying = !solarPlaying;
                lastEditorTick = EditorApplication.timeSinceStartup;
            }

            if (CloudSkyLiteGuiStyle.DrawResetButton(CloudSkyLiteLoc.Tr("重置时刻为 15:00", "15:00に戻す", "Reset to 15:00")))
            {
                Undo.RecordObject(targetMaterial, "Reset CloudSkyLite Time");
                solarPlaying = false;
                CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, 15.0f);
                EditorUtility.SetDirty(targetMaterial);
                SceneView.RepaintAll();
            }

            EditorGUIUtility.labelWidth = prevLW;
        }

        private void DrawMasterCoverageSliderInline()
        {
            float prevLW = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 76f;

            float cov = targetMaterial.GetFloat("_CloudCoverage");
            EditorGUI.BeginChangeCheck();
            float nextCov = EditorGUILayout.Slider(
                CloudSkyLiteLoc.Content("总云量", "雲量", "Cloudiness",
                    "0.0 晴空无云 → 1.8 疏淡积云 → 3.8 经典立体云海 → 6.5 浓云 → 9.0 满天阴云",
                    "0.0 快晴 → 1.8 薄雲 → 3.8 標準積雲 → 6.5 雲海 → 9.0 曇天",
                    "0.0 Clear -> 1.8 Light -> 3.8 Classic Cumulus -> 6.5 Dense -> 9.0 Overcast"),
                cov, 0f, 10f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(targetMaterial, "Set CloudSkyLite Coverage");
                targetMaterial.SetFloat("_CloudCoverage", nextCov);
                selectedPresetIndex = -1;
                EditorUtility.SetDirty(targetMaterial);
                CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                SceneView.RepaintAll();
            }

            if (CloudSkyLiteGuiStyle.DrawSecondaryButton(new GUIContent(cloudAnimPlaying ? "⏸" : "▶",
                CloudSkyLiteLoc.Tr("播放/暂停云层与极光流动动画 (Ctrl+Alt+P)", "雲・オーロラ流動プレビュー (Ctrl+Alt+P)", "Play / Pause live cloud & aurora motion (Ctrl+Alt+P)")), 19f, 26f))
            {
                SetCloudAnimPlayback(!cloudAnimPlaying);
            }

            if (CloudSkyLiteGuiStyle.DrawResetButton(CloudSkyLiteLoc.Tr("重置总云量为 3.8", "3.8に戻す", "Reset coverage to 3.8")))
            {
                Undo.RecordObject(targetMaterial, "Reset CloudSkyLite Coverage");
                targetMaterial.SetFloat("_CloudCoverage", 3.8f);
                EditorUtility.SetDirty(targetMaterial);
                CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                SceneView.RepaintAll();
            }

            EditorGUIUtility.labelWidth = prevLW;
        }

        // =====================================================================
        // 自适应双列/单列卡片网格路由与实时搜索过滤
        // =====================================================================
        private void DrawMainContentArea()
        {
            bool searching = HasSearch;
            int activeTab = searching ? 0 : Mathf.Clamp(tab, 0, 5);
            if (activeTab == 5 && !searching)
            {
                DrawPublishAndLabTab();
                return;
            }

            bool twoColumns = !searching && position.width >= 720f;
            float colWidth = (position.width - 36f) * 0.5f;

            if (activeTab == 0)
            {
                if (twoColumns)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(colWidth)))
                        {
                            DrawPrimaryCloudsCard();
                            DrawCloudPaintCard(compact: true);
                            DrawHighCloudsCard();
                        }
                        GUILayout.Space(10f);
                        using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                        {
                            DrawDayNightCycleCard();
                            DrawAtmosphereCard();
                            DrawCloudLightingCard();
                            DrawAuroraCard();
                            DrawMoonAndStarsCard();
                            DrawRainbowCard();
                        }
                    }
                }
                else
                {
                    DrawPrimaryCloudsCard();
                    DrawCloudPaintCard(compact: true);
                    DrawHighCloudsCard();
                    DrawDayNightCycleCard();
                    DrawAtmosphereCard();
                    DrawCloudLightingCard();
                    DrawAuroraCard();
                    DrawMoonAndStarsCard();
                    DrawRainbowCard();
                }
            }
            else if (activeTab == 1)
            {
                if (twoColumns)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(colWidth)))
                        {
                            DrawPrimaryCloudsCard();
                        }
                        GUILayout.Space(10f);
                        using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                        {
                            DrawHighCloudsCard();
                        }
                    }
                    DrawCloudPaintCard(compact: false);
                }
                else
                {
                    DrawPrimaryCloudsCard();
                    DrawCloudPaintCard(compact: false);
                    DrawHighCloudsCard();
                }
            }
            else if (activeTab == 2)
            {
                if (twoColumns)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(colWidth)))
                        {
                            DrawDayNightCycleCard();
                            DrawCloudLightingCard();
                        }
                        GUILayout.Space(10f);
                        using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                        {
                            DrawAtmosphereCard();
                        }
                    }
                }
                else
                {
                    DrawDayNightCycleCard();
                    DrawAtmosphereCard();
                    DrawCloudLightingCard();
                }
            }
            else if (activeTab == 3)
            {
                if (twoColumns)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(colWidth)))
                        {
                            DrawAuroraCard();
                        }
                        GUILayout.Space(10f);
                        using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                        {
                            DrawMoonAndStarsCard();
                        }
                    }
                }
                else
                {
                    DrawAuroraCard();
                    DrawMoonAndStarsCard();
                }
            }
            else if (activeTab == 4)
            {
                DrawRainbowCard();
            }
        }

        // =====================================================================
        // 各功能模块圆角折叠卡片
        // =====================================================================
        private void DrawPrimaryCloudsCard()
        {
            if (!MatchesSearch("云 主云 积云 厚度 云底 步数 花菜 风速 镜子 雨量 雪量 雨雪 降雪量 cloud cumulus base thickness steps wind mirror rain snow"))
                return;

            bool open = HasSearch || foldPrimaryClouds;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("2.5D 主云层（真三维翻页雕刻）", "2.5D メイン雲層（3Dアトラス彫刻）", "2.5D Main Clouds (3D Flipbook)"),
                CloudSkyLiteGuiStyle.AccentSky, ref open, "0 Texture3D"))
            {
                if (!HasSearch) foldPrimaryClouds = open;
                return;
            }
            if (!HasSearch) foldPrimaryClouds = open;

            DrawFloatProp("_CloudCoverage", CloudSkyLiteLoc.Tr("总云量 (0~10)", "総雲量 (0~10)", "Cloud Coverage"), 0f, 10f, 3.8f);
            DrawToggleProp("_CloudSkyExplicitPrecip", CloudSkyLiteLoc.Tr("独立设置雨雪量", "雨雪量を個別指定", "Use Explicit Rain and Snow"), false);
            if (targetMaterial.HasProperty("_CloudSkyExplicitPrecip") && targetMaterial.GetFloat("_CloudSkyExplicitPrecip") > 0.5f)
            {
                DrawFloatProp("_CloudSkyRain", CloudSkyLiteLoc.Tr("雨量", "雨量", "Rain Intensity"), 0f, 1f, 0f);
                DrawFloatProp("_CloudSkySnow", CloudSkyLiteLoc.Tr("雪量", "降雪量", "Snow Intensity"), 0f, 1f, 0f);
            }
            DrawIntProp("_CloudSteps", CloudSkyLiteLoc.Tr("壳层采样步数", "サンプルステップ数", "2.5D Shell Steps"), 8, 32, 20);
            DrawFloatProp("_CloudBase", CloudSkyLiteLoc.Tr("云底高度 (m)", "雲底高度 (m)", "Cloud Base (m)"), 350f, 5000f, 680f);
            DrawFloatProp("_CloudThickness", CloudSkyLiteLoc.Tr("云层厚度 (m)", "雲層の厚さ (m)", "Cloud Thickness (m)"), 300f, 3000f, 1080f);
            DrawFloatProp("_DetailStrength", CloudSkyLiteLoc.Tr("三维花菜雕刻强度", "3Dカリフラワー彫刻", "3D Cauliflower Carving"), 0f, 2.0f, 1.22f);
            DrawWindSpeedSlider();
            DrawFloatProp("_MirrorQuality", CloudSkyLiteLoc.Tr("VRChat 镜中画质 (0=隐藏)", "VRChatミラー品質", "VRChat Mirror Quality"), 0f, 1f, 0.5f);

            if (ExpertMode || HasSearch)
            {
                CloudSkyLiteGuiStyle.DrawSubHeader(CloudSkyLiteLoc.Tr("专家形态与演化微调", "詳細シェイプ・進化設定", "Expert Shape & Evolution"));
                DrawFloatProp("_CloudScale", CloudSkyLiteLoc.Tr("宏观云街尺度 (m)", "マクロ雲スケール (m)", "Macro Scale (m)"), 4000f, 36000f, 12000f);
                DrawFloatProp("_DetailScale", CloudSkyLiteLoc.Tr("三维晶胞尺度 (m)", "3Dセルスケール (m)", "3D Detail Scale (m)"), 400f, 4000f, 1180f);
                DrawFloatProp("_DetailVerticalShift", CloudSkyLiteLoc.Tr("纵向立体拉伸比", "縦方向アスペクト", "Vertical Aspect"), 0f, 2.0f, 0.65f);
                DrawFloatProp("_ErosionPower", CloudSkyLiteLoc.Tr("花菜内凹锐度", "浸食カーブ指数", "Erosion Power"), 1.0f, 4.0f, 3.0f);
                DrawFloatProp("_CloudExtinction", CloudSkyLiteLoc.Tr("云体光学浓度", "雲の光学密度", "Optical Extinction"), 0.2f, 6.0f, 1.85f);
                DrawFloatProp("_SoftRimWidth", CloudSkyLiteLoc.Tr("云边柔透羽化", "雲縁のフェザー幅", "Soft Rim Width"), 0f, 1f, 0.20f);
                DrawFloatProp("_BillowPlumpness", CloudSkyLiteLoc.Tr("云包圆润饱满度", "雲塊の丸み", "Billow Plumpness"), 0f, 1f, 0.12f);
                DrawFloatProp("_HeightShear", CloudSkyLiteLoc.Tr("高空风切变倾角", "高度風シアー", "Wind Height Shear"), 0f, 0.5f, 0.16f);
                DrawFloatProp("_EvolutionSpeed", CloudSkyLiteLoc.Tr("云形原地演化速度", "その場変形速度", "Morph Speed"), 0f, 3f, 0.65f);
                DrawFloatProp("_MaxCloudDistance", CloudSkyLiteLoc.Tr("最远渲染距离 (m)", "最大描画距離 (m)", "Max Distance (m)"), 15000f, 90000f, 50000f);
            }

            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawCloudPaintCard(bool compact)
        {
            if (!MatchesSearch("手绘 刷云 分布 晴空洞 画板 地图 缩放 paint brush map zoom clear hole custom"))
                return;
            if (!targetMaterial.HasProperty("_UseCloudPaint"))
                return;

            bool open = HasSearch || foldCloudPaint;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("可缩放天穹手绘战术云图 (按 M 弹出大窗)", "ズーム対応・手描きスカイマップ (Mで拡大窓)", "Zoomable Tactical Cloud Map (Press M)"),
                CloudSkyLiteGuiStyle.AccentGold, ref open, $"{mapController.Zoom:F1}x · 512²"))
            {
                if (!HasSearch) foldCloudPaint = open;
                return;
            }
            if (!HasSearch) foldCloudPaint = open;

            float inlineHeight = compact ? 320f : Mathf.Clamp(position.width * 0.56f, 360f, 520f);
            DrawCloudPainterBody(inlineHeight);
            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawCloudPainterBody(float canvasSize)
        {
            if (mapController == null)
                mapController = new CloudSkyLiteMapController();
            mapController.DrawControlsAndMap(
                targetMaterial,
                this,
                canvasSize,
                showPopoutButton: true,
                onPresetDetached: () => selectedPresetIndex = -1);
        }

        private void DrawHighCloudsCard()
        {
            if (!MatchesSearch("高云 卷云 高积云 cirrus altocumulus high cloud"))
                return;

            bool open = HasSearch || foldHighClouds;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("2D 高空卷云与高积云", "2D 高層雲 (巻雲・高積雲)", "2D High Clouds (Cirrus / Alto)"),
                CloudSkyLiteGuiStyle.AccentSky, ref open, "1-Layer 2D"))
            {
                if (!HasSearch) foldHighClouds = open;
                return;
            }
            if (!HasSearch) foldHighClouds = open;

            DrawToggleProp("_HighClouds", CloudSkyLiteLoc.Tr("开启高空薄云层", "高層雲を有効化", "Enable 2D High Clouds"), true);
            if (targetMaterial.GetFloat("_HighClouds") > 0.5f)
            {
                DrawEnumPopup("_HighCloudStyle", CloudSkyLiteLoc.Tr("高云形态", "高層雲タイプ", "High Cloud Style"), CloudSkyLiteLoc.HighCloudStyleLabels(), 0);
                DrawFloatProp("_HighCloudCoverage", CloudSkyLiteLoc.Tr("高云覆盖率", "高層雲カバー率", "Coverage"), 0f, 1f, 0.36f);
                DrawFloatProp("_HighCloudOpacity", CloudSkyLiteLoc.Tr("高云不透明度", "高層雲の不透明度", "Opacity"), 0f, 1f, 0.24f);
                DrawFloatProp("_HighCloudLightResponse", CloudSkyLiteLoc.Tr("晚霞受光响应", "夕焼け受光感度", "Sunset Response"), 0f, 2f, 1.0f);
                if (ExpertMode || HasSearch)
                {
                    DrawFloatProp("_HighCloudAltitude", CloudSkyLiteLoc.Tr("高云海拔 (m)", "高層雲高度 (m)", "Altitude (m)"), 5000f, 14000f, 8200f);
                    DrawFloatProp("_HighCloudScale", CloudSkyLiteLoc.Tr("高云铺展尺度 (m)", "高層雲スケール (m)", "Scale (m)"), 6000f, 60000f, 22000f);
                    DrawFloatProp("_HighCloudRotation", CloudSkyLiteLoc.Tr("云丝走向角 (°)", "流向角 (°)", "Heading (deg)"), 0f, 360f, 25f);
                    DrawFloatProp("_HighCloudWindSpeed", CloudSkyLiteLoc.Tr("高空风速 (m/s)", "高層風速 (m/s)", "Wind Speed (m/s)"), 0f, 80f, 28f);
                    DrawColorProp("_HighCloudTint", CloudSkyLiteLoc.Tr("高云染色", "高層雲カラー", "High Cloud Tint"), Color.white, true);
                }
            }
            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawDayNightCycleCard()
        {
            if (!MatchesSearch("日夜 时间 时钟 太阳 轨迹 昼夜 sun time clock cycle orbit"))
                return;

            bool open = HasSearch || foldDayNightCycle;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("24 小时日夜交替与日月轨迹", "24時間昼夜サイクル・太陽月軌道", "24h Day-Night Cycle & Trajectory"),
                CloudSkyLiteGuiStyle.AccentGold, ref open, "24h Sync"))
            {
                if (!HasSearch) foldDayNightCycle = open;
                return;
            }
            if (!HasSearch) foldDayNightCycle = open;

            DrawEnumPopup("_SunControlMode", CloudSkyLiteLoc.Tr("太阳驱动模式", "太陽制御モード", "Sun Drive Mode"), CloudSkyLiteLoc.SunControlLabels(), 1);

            float curHour = targetMaterial.GetFloat("_TimeOfDay");
            if (CloudSkyLiteGuiStyle.DrawCelestialElevationGraph(targetMaterial, curHour, out float graphHour))
            {
                Undo.RecordObject(targetMaterial, "Scrub 24h Graph");
                solarPlaying = false;
                selectedPresetIndex = -1;
                CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, graphHour);
                EditorUtility.SetDirty(targetMaterial);
                SceneView.RepaintAll();
            }

            if (solarPlaying)
                previewHoursPerSecond = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("编辑器预览倍速 (时/秒)", "プレビュー速度 (時/秒)", "Preview Speed (hrs/s)"), previewHoursPerSecond, 0.1f, 6f);

            if (Mathf.RoundToInt(targetMaterial.GetFloat("_SunControlMode")) == 2)
                DrawFloatProp("_AutoCycleSpeed", CloudSkyLiteLoc.Tr("运行时自动昼夜速度 (时/分)", "自動サイクル速度 (時/分)", "Auto Speed (hrs/min)"), 0f, 24f, 0f);

            DrawColorProp("_SunColor", CloudSkyLiteLoc.Tr("太阳光色", "太陽カラー", "Sun Color"), new Color(1f, 0.98f, 0.94f, 1f), true);
            DrawFloatProp("_SunIntensity", CloudSkyLiteLoc.Tr("太阳光强", "太陽強度", "Solar Intensity"), 0f, 40f, 14f);

            if (ExpertMode || HasSearch)
            {
                EditorGUI.BeginChangeCheck();
                DrawFloatProp("_SunLatitudeTilt", CloudSkyLiteLoc.Tr("太阳轨道纬度倾角 (°)", "太陽軌道傾斜角 (°)", "Orbit Tilt (deg)"), 0f, 75f, 28f);
                DrawFloatProp("_SunAzimuthOffset", CloudSkyLiteLoc.Tr("日出日落方位旋转 (°)", "太陽方位オフセット (°)", "Orbit Azimuth (deg)"), 0f, 360f, 0f);
                if (EditorGUI.EndChangeCheck())
                    CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, targetMaterial.GetFloat("_TimeOfDay"));
                DrawFloatProp("_SunAngularRadius", CloudSkyLiteLoc.Tr("太阳视半径 (°)", "太陽視半径 (°)", "Sun Radius (deg)"), 0.1f, 2.0f, 0.27f);
            }

            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawAtmosphereCard()
        {
            if (!MatchesSearch("大气 曝光 蓝调 臭氧 瑞利 气溶胶 atmosphere exposure blue hour ozone haze"))
                return;

            bool open = HasSearch || foldAtmosphere;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("物理光谱大气、蓝调与曝光", "物理スペクトル大気・ブルーアワー・露出", "Spectral Atmosphere & Blue Hour"),
                CloudSkyLiteGuiStyle.AccentPrimary, ref open, "4-Band LUT"))
            {
                if (!HasSearch) foldAtmosphere = open;
                return;
            }
            if (!HasSearch) foldAtmosphere = open;

            DrawFloatProp("_Exposure", CloudSkyLiteLoc.Tr("基础曝光", "ベース露出", "Base Exposure"), 0.1f, 3.0f, 0.78f);
            DrawFloatProp("_TwilightAutoExposure", CloudSkyLiteLoc.Tr("晨昏/星夜自动曝光补偿", "薄明・夜間の自動露出", "Twilight Auto Exposure"), 0f, 1f, 0.82f);
            DrawFloatProp("_TwilightBlueClarity", CloudSkyLiteLoc.Tr("蓝调时刻宝石蓝通透度", "ブルーアワー群青透明度", "Blue Hour Sapphire Clarity"), 0f, 1f, 0.65f);
            DrawToggleProp("_ToneMap", CloudSkyLiteLoc.Tr("ACES 电影级色调映射", "ACES トーンマップ", "ACES Tone Mapping"), true);

            if (ExpertMode || HasSearch)
            {
                CloudSkyLiteGuiStyle.DrawSubHeader(CloudSkyLiteLoc.Tr("大气介质浓度（修改后点下方重烘 24h 查表）", "大気媒質パラメータ（変更後はLUT再生成）", "Medium Densities (Rebake LUT after edit)"));
                DrawFloatProp("_AirDensity", CloudSkyLiteLoc.Tr("瑞利空气分子密度", "レイリー空気密度", "Rayleigh Air Density"), 0.2f, 2.5f, 1.0f);
                DrawFloatProp("_AerosolDensity", CloudSkyLiteLoc.Tr("气溶胶雾霾浓度", "エアロゾル濃度", "Aerosol Haze"), 0.1f, 3.0f, 1.0f);
                DrawFloatProp("_OzoneDensity", CloudSkyLiteLoc.Tr("臭氧带吸收倍率", "オゾン吸収倍率", "Ozone Absorption"), 0.2f, 2.5f, 1.0f);
                DrawColorProp("_GroundColor", CloudSkyLiteLoc.Tr("地表反照颜色", "地表アルベド色", "Ground Albedo"), new Color(0.12f, 0.14f, 0.16f, 1f), false);

                GUILayout.Space(3f);
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content(
                    "重新烘焙 24h 光谱大气查表 (~0.3 秒)", "24h スペクトル大気LUTを再生成", "Rebake 24h Spectral Sky LUTs (~0.3s)"), 22f))
                {
                    CloudSkyLiteBaker.RebakeAtmosphereForMaterial(targetMaterial);
                    SceneView.RepaintAll();
                }
            }

            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawCloudLightingCard()
        {
            if (!MatchesSearch("受光 散射 银边 天青 远景 雾 地面 云影 阴影 投射 cloud light silver scatter ambient haze ground shadow cookie"))
                return;

            bool open = HasSearch || foldCloudLighting;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("云层日夜受光、空气透视与地面云影", "雲ライティング・空気遠近・地上雲影", "Cloud Lighting & Ground Shadows"),
                CloudSkyLiteGuiStyle.AccentTeal, ref open, CloudSkyLiteBaker.IsGroundCloudShadowEnabled() ? "Cloud Shadow ON" : null))
            {
                if (!HasSearch) foldCloudLighting = open;
                return;
            }
            if (!HasSearch) foldCloudLighting = open;

            DrawColorProp("_CloudTint", CloudSkyLiteLoc.Tr("云体反照染色", "雲アルベド色", "Cloud Albedo Tint"), new Color(0.98f, 0.99f, 1f, 1f), false);
            DrawFloatProp("_SkyBlueShadowTint", CloudSkyLiteLoc.Tr("云腹天青色阴影", "雲底の青空影", "Sky-Blue Belly Shadow"), 0f, 1f, 0.34f);
            DrawFloatProp("_PhiFwdIntensity", CloudSkyLiteLoc.Tr("云内多重散射通透感", "雲内部の多重散乱", "Internal Diffusion Glow"), 0f, 1.5f, 0.62f);
            DrawFloatProp("_AmbientIntensity", CloudSkyLiteLoc.Tr("天空环境光强度", "環境ライト強度", "Sky Ambient Intensity"), 0f, 3f, 0.80f);
            DrawFloatProp("_MoonCloudIntensity", CloudSkyLiteLoc.Tr("夜晚月光照云强度", "月光の雲照射", "Moon Cloud Illumination"), 0f, 6f, 1.65f);
            DrawFloatProp("_AerialPerspective", CloudSkyLiteLoc.Tr("远景云空气透视雾感", "遠景の空気遠近感", "Horizon Aerial Haze"), 0f, 3f, 1.05f);

            if (ExpertMode || HasSearch)
            {
                DrawFloatProp("_ForwardScattering", CloudSkyLiteLoc.Tr("前向银边散射", "前方シルバーライニング", "Forward Silver-Lining"), 0f, 0.9f, 0.72f);
                DrawFloatProp("_MultipleScattering", CloudSkyLiteLoc.Tr("多阶散射保持率", "多重散乱減衰率", "Multiple Scattering"), 0f, 0.9f, 0.58f);
                DrawFloatProp("_BackdropTranslucency", CloudSkyLiteLoc.Tr("薄云边缘透天光", "雲縁の背景透過", "Rim Sky Translucency"), 0f, 1.5f, 0.55f);
                DrawFloatProp("_SunCloudIntensity", CloudSkyLiteLoc.Tr("白天太阳照云倍率", "太陽の雲照射", "Sun Cloud Illumination"), 0f, 4f, 1.25f);
                DrawFloatProp("_StarCloudIntensity", CloudSkyLiteLoc.Tr("星河微光照云倍率", "星明かりの雲照射", "Star Cloud Ambient"), 0f, 4f, 1.15f);
            }

            // 地面动态云影投射（256×256 CustomRenderTexture Light Cookie，零运行时 C# 脚本）
            CloudSkyLiteGuiStyle.DrawSubHeader(CloudSkyLiteLoc.Tr(
                "地面动态云影投射（VRChat 零脚本 Light Cookie）",
                "地上への動的雲影投影（VRChat 0スクリプト Cookie）",
                "Dynamic Ground Cloud Shadows (0-Script Light Cookie)"));

            Light sunLight = CloudSkyLiteBaker.FindPrimaryDirectionalLight();
            if (sunLight == null)
            {
                CloudSkyLiteGuiStyle.DrawMutedNote(CloudSkyLiteLoc.Tr(
                    "当前场景未检测到平行光 (Directional Light)，添加太阳平行光后即可一键投射随风流动的地面云影。",
                    "シーンに Directional Light が見つかりません。",
                    "No Directional Light found in scene. Add a Sun Directional Light to enable cloud shadows."));
            }
            else
            {
                bool shadowOn = CloudSkyLiteBaker.IsGroundCloudShadowEnabled();
                EditorGUI.BeginChangeCheck();
                bool nextShadowOn = EditorGUILayout.Toggle(CloudSkyLiteLoc.Tr(
                    "开启地面动态云影投射", "地上雲影を有効化", "Enable Ground Cloud Shadows"), shadowOn);
                if (EditorGUI.EndChangeCheck())
                {
                    if (nextShadowOn)
                        CloudSkyLiteBaker.EnableGroundCloudShadowCookie(targetMaterial);
                    else
                        CloudSkyLiteBaker.DisableGroundCloudShadowCookie();
                    SceneView.RepaintAll();
                }

                if (nextShadowOn)
                {
                    Material cookieMat = CloudSkyLiteBaker.GetGroundShadowMaterial();
                    if (cookieMat != null)
                    {
                        EditorGUI.BeginChangeCheck();
                        float sStr = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("地面云影深浅", "雲影の濃さ", "Shadow Strength"),
                            cookieMat.GetFloat("_ShadowStrength"), 0f, 0.85f);
                        float sSoft = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("云影边缘柔化", "雲影の柔らかさ", "Edge Softness"),
                            cookieMat.GetFloat("_ShadowSoftness"), 0.03f, 0.45f);
                        float sTile = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("云影图案密度", "雲影パターン密度", "Pattern Density"),
                            cookieMat.GetFloat("_ShadowTileScale"), 0.5f, 4.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(cookieMat, "Edit Ground Cloud Shadow");
                            cookieMat.SetFloat("_ShadowStrength", sStr);
                            cookieMat.SetFloat("_ShadowSoftness", sSoft);
                            cookieMat.SetFloat("_ShadowTileScale", sTile);
                            EditorUtility.SetDirty(cookieMat);
                            CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                            SceneView.RepaintAll();
                        }
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextCookieSize = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("地面投射范围 (m)", "投影スケール (m)", "Ground Scale (m)"),
                        sunLight.cookieSize, 60f, 1600f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(sunLight, "Edit Cloud Shadow Size");
                        sunLight.cookieSize = nextCookieSize;
                        EditorUtility.SetDirty(sunLight);
                        SceneView.RepaintAll();
                    }
                }
            }

            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawAuroraCard()
        {
            if (!MatchesSearch("极光 北极光 幕帘 aurora northern lights"))
                return;

            bool open = HasSearch || foldAurora;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("夜空北极光幕帘（厚云后自动早退）", "オーロラ（厚い雲の背後で自動省略）", "Northern Lights (Aurora Borealis)"),
                CloudSkyLiteGuiStyle.AccentEmerald, ref open, "Night Only"))
            {
                if (!HasSearch) foldAurora = open;
                return;
            }
            if (!HasSearch) foldAurora = open;

            DrawToggleProp("_AuroraEnabled", CloudSkyLiteLoc.Tr("开启夜空极光", "オーロラを有効化", "Enable Aurora"), true);
            if (targetMaterial.GetFloat("_AuroraEnabled") > 0.5f)
            {
                DrawFloatProp("_AuroraIntensity", CloudSkyLiteLoc.Tr("极光亮度", "オーロラ輝度", "Aurora Intensity"), 0f, 4f, 0.62f);
                DrawFloatProp("_AuroraHeading", CloudSkyLiteLoc.Tr("极光方位角 (°)", "方位角 (°)", "Compass Heading (deg)"), 0f, 360f, 0f);
                DrawFloatProp("_AuroraSpeed", CloudSkyLiteLoc.Tr("幕帘舞动速度", "揺らぎ速度", "Motion Speed"), 0f, 2f, 0.35f);
                DrawColorProp("_AuroraLowerColor", CloudSkyLiteLoc.Tr("底部氧原子绿", "下部カラー (緑)", "Lower Color (Green)"), new Color(0.12f, 1.0f, 0.42f, 1f), true);
                DrawColorProp("_AuroraMiddleColor", CloudSkyLiteLoc.Tr("中段过渡青", "中部カラー (青緑)", "Middle Color (Cyan)"), new Color(0.08f, 0.82f, 0.75f, 1f), true);
                DrawColorProp("_AuroraUpperColor", CloudSkyLiteLoc.Tr("顶部高空紫红", "上部カラー (紫紅)", "Upper Color (Magenta)"), new Color(0.68f, 0.16f, 0.45f, 1f), true);

                if (ExpertMode || HasSearch)
                {
                    DrawIntProp("_AuroraLayers", CloudSkyLiteLoc.Tr("极光幕帘层数", "カーテン層数", "Curtain Layers"), 1, 3, 2);
                    DrawIntProp("_AuroraSamples", CloudSkyLiteLoc.Tr("极光步进采样数", "レイサンプル数", "Ray Samples"), 16, 64, 36);
                    DrawFloatProp("_AuroraCurl", CloudSkyLiteLoc.Tr("幕帘折叠卷曲度", "カーテンのうねり", "Curtain Curl"), 0f, 1f, 0.72f);
                    DrawFloatProp("_AuroraDetail", CloudSkyLiteLoc.Tr("竖向光柱丝缕感", "縦スジの細かさ", "Vertical Rays"), 0f, 1f, 0.72f);
                }
            }
            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawMoonAndStarsCard()
        {
            if (!MatchesSearch("月亮 月相 月华 星空 星星 银河 moon lunar corona stars milky way galaxy"))
                return;

            bool open = HasSearch || foldMoonAndStars;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("月亮、月华、星空与银河", "月・月光冠・星空・天の川", "Moon, Stars & Milky Way"),
                CloudSkyLiteGuiStyle.AccentNight, ref open))
            {
                if (!HasSearch) foldMoonAndStars = open;
                return;
            }
            if (!HasSearch) foldMoonAndStars = open;

            DrawToggleProp("_MoonEnabled", CloudSkyLiteLoc.Tr("开启物理月面", "月を表示", "Enable Moon"), false);
            if (targetMaterial.GetFloat("_MoonEnabled") > 0.5f)
            {
                DrawToggleProp("_AutoOppositeMoon", CloudSkyLiteLoc.Tr("月亮自动与太阳对轨升降", "太陽と反対軌道で自動昇降", "Auto-Orbit Opposite Sun"), false);
                DrawFloatProp("_MoonAngularRadius", CloudSkyLiteLoc.Tr("月亮视半径 (°)", "月の視半径 (°)", "Moon Radius (deg)"), 0.2f, 3.0f, 0.65f);
                DrawFloatProp("_MoonIntensity", CloudSkyLiteLoc.Tr("月光夜空照明强度", "月光の夜空照明", "Moon Sky Illumination"), 0f, 0.5f, 0.068f);
                DrawFloatProp("_LunarCoronaStrength", CloudSkyLiteLoc.Tr("薄云月华彩环强度", "月光冠 (コロナ) 強度", "Lunar Corona Glow"), 0f, 2f, 0.65f);
            }

            GUILayout.Space(3f);
            DrawToggleProp("_StarsEnabled", CloudSkyLiteLoc.Tr("开启繁星闪烁", "星空を表示", "Enable Stars"), true);
            if (targetMaterial.GetFloat("_StarsEnabled") > 0.5f)
            {
                DrawFloatProp("_StarIntensity", CloudSkyLiteLoc.Tr("星光亮度", "星の明るさ", "Star Brightness"), 0f, 4f, 1.15f);
                if (ExpertMode || HasSearch)
                {
                    DrawFloatProp("_StarDensity", CloudSkyLiteLoc.Tr("程序化星点密度", "星の密度", "Star Density"), 0f, 2f, 1.0f);
                    DrawFloatProp("_StarScintillation", CloudSkyLiteLoc.Tr("大气星光闪烁度", "星の瞬き", "Star Twinkle"), 0f, 0.6f, 0.18f);
                }
            }

            DrawToggleProp("_GalaxyEnabled", CloudSkyLiteLoc.Tr("开启璀璨银河带", "天の川を表示", "Enable Milky Way"), true);
            if (targetMaterial.GetFloat("_GalaxyEnabled") > 0.5f)
                DrawFloatProp("_GalaxyIntensity", CloudSkyLiteLoc.Tr("银河亮度", "天の川の明るさ", "Milky Way Brightness"), 0f, 4f, 1.0f);

            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        private void DrawRainbowCard()
        {
            if (!MatchesSearch("彩虹 双虹 主虹 副霓 rainbow bow"))
                return;

            bool open = HasSearch || foldRainbow;
            if (!CloudSkyLiteGuiStyle.BeginFoldoutCard(
                CloudSkyLiteLoc.Tr("白天物理双彩虹（零贴图解析色散）", "物理二重虹（0テクスチャ解析光学）", "Physical Double Rainbow (0-Tex)"),
                CloudSkyLiteGuiStyle.AccentStorm, ref open, "41° + 52°"))
            {
                if (!HasSearch) foldRainbow = open;
                return;
            }
            if (!HasSearch) foldRainbow = open;

            DrawToggleProp("_RainbowEnabled", CloudSkyLiteLoc.Tr("开启雨后双彩虹", "二重虹を表示", "Enable Double Rainbow"), false);
            if (targetMaterial.GetFloat("_RainbowEnabled") > 0.5f)
            {
                DrawFloatProp("_RainbowIntensity", CloudSkyLiteLoc.Tr("41° 主虹亮度", "41° 主虹の明るさ", "Primary Bow (41°)"), 0f, 2f, 0.95f);
                DrawFloatProp("_SecondaryRainbowIntensity", CloudSkyLiteLoc.Tr("52° 反序副霓亮度", "52° 副虹の明るさ", "Secondary Bow (52°)"), 0f, 1.5f, 0.38f);
                DrawFloatProp("_RainbowWidth", CloudSkyLiteLoc.Tr("彩虹光谱带宽", "虹の帯幅", "Spectral Band Width"), 0.4f, 2.0f, 1.0f);

                Vector4 pose = targetMaterial.GetVector("_RainbowPose");
                EditorGUI.BeginChangeCheck();
                float az = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("水平方位偏移 (°)", "水平オフセット (°)", "Azimuth Offset (deg)"), pose.x, -180f, 180f);
                float el = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("拱顶仰角偏移 (°)", "仰角オフセット (°)", "Elevation Offset (deg)"), pose.y, -45f, 45f);
                float arc = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("跨度圆弧角 (°)", "アーク角度 (°)", "Arc Span (deg)"), pose.w, 30f, 360f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Edit Rainbow Pose");
                    targetMaterial.SetVector("_RainbowPose", new Vector4(az, el, pose.z, arc));
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
            }
            CloudSkyLiteGuiStyle.EndFoldoutCard();
        }

        // =====================================================================
        // 第 6 页：VRChat 发布与 2.5D 贴图工坊子视图
        // =====================================================================
        private void DrawPublishAndLabTab()
        {
            GUILayout.Space(2f);
            publishSubTab = CloudSkyLiteGuiStyle.DrawSegmentedPills(publishSubTab, CloudSkyLiteLoc.PublishSubTabLabels(), 26f);
            GUILayout.Space(4f);

            if (publishSubTab == 0)
            {
                DrawVrchatPublishCard();
                DrawStaticHdrCubemapCard();
            }
            else if (publishSubTab == 1)
            {
                DrawTextureBakerLabCard();
            }
            else
            {
                CloudSkyLiteGuiStyle.BeginCard(
                    CloudSkyLiteLoc.Tr("可缩放天穹手绘云图工作台 (512×512 HD · 按 M 弹出大窗)", "手描きスカイマップ大型キャンバス (512×512)", "Zoomable HD Cloud Map Deck (512×512)"),
                    CloudSkyLiteGuiStyle.AccentGold, $"{mapController.Zoom:F1}x");
                DrawCloudPainterBody(Mathf.Clamp(position.height - 320f, 380f, 680f));
                CloudSkyLiteGuiStyle.EndCard();
            }
        }

        private void DrawVrchatPublishCard()
        {
            CloudSkyLiteGuiStyle.BeginCard(
                CloudSkyLiteLoc.Tr("VRChat 零脚本实时天空发布", "VRChat ゼロスクリプト公開", "VRChat 0-Script Sky Publish"),
                CloudSkyLiteGuiStyle.AccentPrimary, "VRChat SDK3 Ready");

            bool birpOk = GraphicsSettings.currentRenderPipeline == null;
            bool texReady = CloudSkyLiteBaker.AreGeneratedAssetsReady(targetMaterial);
            string publishPath = CloudSkyLiteBaker.GetScenePublishMaterialPath();

            CloudSkyLiteGuiStyle.DrawMutedNote(
                $"<color=#4ADE80>✓</color> {CloudSkyLiteLoc.Tr("零运行时 C# 脚本（100% 原生材质上传 VRChat，无 Udon 依赖）", "ランタイムC#スクリプトゼロ（VRChat完全対応）", "Zero Runtime C# Scripts (100% Native Material)")}\n" +
                $"<color=#4ADE80>✓</color> {CloudSkyLiteLoc.Tr("D3D11 采样器占用：仅 2 / 16（0 张 3D 体积纹理，整包贴图约 8 MB）", "サンプラー使用数：2 / 16（3Dテクスチャゼロ、約8MB）", "D3D11 Samplers: 2 / 16 (Zero Texture3D, ~8 MB total)")}\n" +
                $"<color={(birpOk ? "#4ADE80" : "#F59E0B")}>{(birpOk ? "✓" : "!")}</color> {CloudSkyLiteLoc.Tr("渲染管线：Built-in Render Pipeline (BIRP)", "描画パイプライン：Built-in RP (BIRP)", "Render Pipeline: Built-in RP (BIRP)")}\n" +
                $"<color={(texReady ? "#4ADE80" : "#F59E0B")}>{(texReady ? "✓" : "!")}</color> {CloudSkyLiteLoc.Tr("当前场景独立输出路径：", "現在のシーン専用出力先：", "Per-Scene Output Path: ")}{publishPath}");

            GUILayout.Space(6f);
            if (CloudSkyLiteGuiStyle.DrawAccentButton(
                CloudSkyLiteLoc.Tr("一键发布 VRChat 零脚本天空材质并应用到当前场景", "VRChat用スカイマテリアルを公開してシーンへ適用", "Publish VRChat 0-Script Sky Material & Sync Scene"),
                CloudSkyLiteGuiStyle.AccentPrimary, 32f))
            {
                PublishVrchatSkyMaterial();
            }

            if (previousPublishedSkybox != null && RenderSettings.skybox != previousPublishedSkybox)
            {
                GUILayout.Space(3f);
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content(
                    "↺ 恢复发布前的场景天空盒材质", "↺ 公開前のスカイボックスに戻す", "↺ Revert to Pre-Publish Skybox"), 22f))
                {
                    RenderSettings.skybox = previousPublishedSkybox;
                    EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                    SceneView.RepaintAll();
                }
            }

            GUILayout.Space(5f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content(
                    "导出 CloudSkyLite.unitypackage 发布包", ".unitypackage を書き出し", "Export .unitypackage"), 24f))
                {
                    CloudSkyLiteBaker.ExportUnityPackage();
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content(
                    "在 Project 中定位当前材质", "Projectで表示", "Ping Active Material"), 24f))
                {
                    EditorGUIUtility.PingObject(targetMaterial);
                }
            }

            CloudSkyLiteGuiStyle.EndCard();
        }

        private void DrawStaticHdrCubemapCard()
        {
            CloudSkyLiteGuiStyle.BeginCard(
                CloudSkyLiteLoc.Tr("一键离线烘焙静态 HDR 天空盒（Quest / 极致省电世界）", "静的 HDR スカイボックス一括ベイク (Quest / 超軽量)", "Static HDR Skybox Baker (Quest / Ultra-Low GPU)"),
                CloudSkyLiteGuiStyle.AccentEmerald, "EXR Cubemap");

            CloudSkyLiteGuiStyle.DrawMutedNote(CloudSkyLiteLoc.Tr(
                "把当前调好的 2.5D 天空（含时刻、手绘云分布、蓝调、极光、星河与彩虹）一键渲染成 6 面体 HDR 全景图 (.exr) 与标准 Skybox/Cubemap 材质。\n" +
                "渲染开销降至极低（<0.1 ms），零脚本全平台通用，特别适合 Quest 安卓一体机与大型多人聚会世界！",
                "現在の 2.5D 空（時刻・手描き雲・ブルーアワー・オーロラ・虹）を 6面体 EXR Cubemap と標準 Skybox/Cubemap マテリアルへ一括ベイクします。\n" +
                "Quest スタンドアロンや大人数ワールドで超軽量に動作します。",
                "Bakes the current 2.5D sky (time, hand-painted clouds, blue hour, aurora, stars & rainbow) into an HDR .exr Cubemap + Skybox/Cubemap material.\n" +
                "Runs at <0.1 ms with zero scripts on Quest standalone & crowded VRChat worlds."));

            GUILayout.Space(4f);
            cubemapResolution = EditorGUILayout.IntPopup(
                CloudSkyLiteLoc.Tr("单面分辨率", "各面の解像度", "Face Resolution"),
                cubemapResolution,
                new[]
                {
                    CloudSkyLiteLoc.Tr("512 px（Quest 超轻 · 极省显存）", "512 px (Quest 超軽量)", "512 px (Quest Ultra-Light)"),
                    CloudSkyLiteLoc.Tr("1024 px（推荐高清 · 通用平衡）", "1024 px (推奨高画質)", "1024 px (Recommended HD)"),
                    CloudSkyLiteLoc.Tr("2048 px（PC 旗舰 · 极致清晰）", "2048 px (PC 最高画質)", "2048 px (PC Flagship)")
                },
                new[] { 512, 1024, 2048 });

            cubemapIncludeAces = EditorGUILayout.Toggle(
                CloudSkyLiteLoc.Tr("保留 ACES 电影色调（直出即所见）", "ACES トーンマップを含める", "Bake ACES Tone Mapping (WYSIWYG)"),
                cubemapIncludeAces);

            GUILayout.Space(5f);
            if (CloudSkyLiteGuiStyle.DrawAccentButton(
                CloudSkyLiteLoc.Tr("一键烘焙静态 HDR 天空盒 (.exr + Skybox/Cubemap)", "静的 HDR スカイボックスを一括ベイク (.exr + Mat)", "One-Click Bake Static HDR Skybox (.exr + Cubemap Mat)"),
                CloudSkyLiteGuiStyle.AccentEmerald, 30f))
            {
                var result = CloudSkyLiteCubemapBaker.BakeStaticHdrSkybox(targetMaterial, cubemapResolution, cubemapIncludeAces);
                if (result != null)
                {
                    lastBakedStaticSkybox = result.BakedSkyboxMaterial;
                    lastBakedExrPath = result.ExrAssetPath;
                    EditorGUIUtility.PingObject(result.BakedSkyboxMaterial);
                }
            }

            if (lastBakedStaticSkybox != null)
            {
                GUILayout.Space(4f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool previewingStatic = RenderSettings.skybox == lastBakedStaticSkybox;
                    if (CloudSkyLiteGuiStyle.DrawSecondaryButton(new GUIContent(previewingStatic
                        ? CloudSkyLiteLoc.Tr("切回 2.5D 实时动态天空", "2.5D リアルタイム空に戻す", "Switch Back to Live 2.5D Sky")
                        : CloudSkyLiteLoc.Tr("预览刚烘焙的静态天空盒", "ベイク済み静的空をプレビュー", "Preview Baked Static Skybox")), 22f))
                    {
                        RenderSettings.skybox = previewingStatic ? targetMaterial : lastBakedStaticSkybox;
                        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                        SceneView.RepaintAll();
                    }
                    if (!string.IsNullOrEmpty(lastBakedExrPath) && CloudSkyLiteGuiStyle.DrawSecondaryButton(
                        CloudSkyLiteLoc.Content("定位 .exr 文件", ".exr を表示", "Ping .exr"), 22f, 100f))
                    {
                        Object exrObj = AssetDatabase.LoadAssetAtPath<Object>(lastBakedExrPath);
                        if (exrObj != null) EditorGUIUtility.PingObject(exrObj);
                    }
                }
            }

            CloudSkyLiteGuiStyle.EndCard();
        }

        private void DrawTextureBakerLabCard()
        {
            CloudSkyLiteGuiStyle.BeginCard(
                CloudSkyLiteLoc.Tr("2.5D 云图与 24h 光谱查表烘焙工坊", "2.5D 雲テクスチャ・24h大気LUT生成工房", "2.5D Cloud & 24h Spectral LUT Baker"),
                CloudSkyLiteGuiStyle.AccentTeal, "GPU Compute");

            using (new EditorGUILayout.HorizontalScope())
            {
                bakeResolution = EditorGUILayout.IntPopup(
                    CloudSkyLiteLoc.Tr("2D 云图集分辨率", "テクスチャ解像度", "Atlas Resolution"),
                    bakeResolution,
                    new[] { "512 (超轻 ~2 MB)", "1024 (推荐 ~8 MB)", "2048 (超清 ~20 MB)" },
                    new[] { 512, 1024, 2048 });
                bakeSeed = EditorGUILayout.IntField(CloudSkyLiteLoc.Tr("随机种子", "シード値", "Seed"), bakeSeed, GUILayout.Width(135f));
            }

            GUILayout.Space(4f);
            if (CloudSkyLiteGuiStyle.DrawAccentButton(
                CloudSkyLiteLoc.Tr("GPU 一键重烘全套 2.5D 云图集 + 24h 光谱查表", "GPUで全テクスチャ・24h大気LUTを再生成", "Rebake All 2.5D Cloud Atlases & 24h Sky LUTs"),
                CloudSkyLiteGuiStyle.AccentPrimary, 30f))
            {
                CloudSkyLiteAssets assets = CloudSkyLiteBaker.BakeAllAssets(bakeResolution, (uint)Mathf.Max(bakeSeed, 1), targetMaterial);
                CloudSkyLiteBaker.BindAssetsToMaterial(targetMaterial, assets, true);
                EditorUtility.SetDirty(targetMaterial);
                AssetDatabase.SaveAssets();
                RefreshLabPreview();
                SceneView.RepaintAll();
            }

            CloudSkyLiteGuiStyle.DrawSubHeader(CloudSkyLiteLoc.Tr("实时贴图通道检视器", "テクスチャチャンネルプレビュー", "Live Atlas Channel Inspector"));
            EditorGUI.BeginChangeCheck();
            labPreviewSlot = CloudSkyLiteGuiStyle.DrawSegmentedPills(labPreviewSlot, new[]
            {
                "宏观云街", "8×8三维花菜", "2D高空云", "五档剖面", "24h光谱天穹"
            }, 23f);
            GUILayout.Space(3f);
            labChannelMode = CloudSkyLiteGuiStyle.DrawSegmentedPills(labChannelMode, new[] { "RGB", "R", "G", "B", "A" }, 22f);
            if (EditorGUI.EndChangeCheck() || labPreviewTex == null)
                RefreshLabPreview();

            if (labPreviewTex != null)
            {
                GUILayout.Space(6f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    Rect r = GUILayoutUtility.GetRect(196f, 196f, GUILayout.Width(196f), GUILayout.Height(196f));
                    EditorGUI.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), CloudSkyLiteGuiStyle.CardBorder);
                    GUI.DrawTexture(r, labPreviewTex, ScaleMode.ScaleToFit, false);
                    GUILayout.FlexibleSpace();
                }
            }

            CloudSkyLiteGuiStyle.EndCard();
        }

        private void RefreshLabPreview()
        {
            if (targetMaterial == null) return;
            string prop = "_Cloud25DDetailTex";
            if (labPreviewSlot == 0) prop = "_Cloud25DFormTex";
            else if (labPreviewSlot == 1) prop = "_Cloud25DDetailTex";
            else if (labPreviewSlot == 2) prop = "_HighCloud2DTex";
            else if (labPreviewSlot == 3) prop = "_Cloud25DProfileTex";
            else if (labPreviewSlot == 4) prop = "_Sky24hAtlasTex";
            Texture src = targetMaterial.HasProperty(prop) ? targetMaterial.GetTexture(prop) : null;
            labPreviewTex = CloudSkyLiteBaker.BuildChannelPreview(src, labChannelMode, labPreviewTex);
        }

        // =====================================================================
        // 底部常驻 VRChat 零脚本就绪发布栏
        // =====================================================================
        private void DrawBottomVrchatFooter()
        {
            Rect bar = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, CloudSkyLiteGuiStyle.BannerBg);
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 1f), CloudSkyLiteGuiStyle.BannerBorder);
            }
            GUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10f);
                bool texOk = CloudSkyLiteBaker.AreGeneratedAssetsReady(targetMaterial);
                string readiness =
                    $"<color=#4ADE80>✓</color> {CloudSkyLiteLoc.Tr("零运行时脚本", "0スクリプト", "0-Script")}   " +
                    $"<color={(texOk ? "#4ADE80" : "#F59E0B")}>{(texOk ? "✓" : "!")}</color> {CloudSkyLiteLoc.Tr("2.5D图集就绪", "2.5D準備完了", "2.5D Ready")}   " +
                    $"<color=#38BDF8>✓</color> {CloudSkyLiteLoc.Tr("采样器 2/16", "サンプラー 2/16", "Samplers 2/16")}";

                if (position.width >= 540f)
                {
                    if (s_footerRichMini == null)
                        s_footerRichMini = new GUIStyle(EditorStyles.miniLabel) { richText = true };
                    GUILayout.Label(readiness, s_footerRichMini, GUILayout.Height(26f));
                }

                GUILayout.FlexibleSpace();
                float btnW = position.width >= 540f ? 216f : Mathf.Max(180f, position.width - 24f);
                if (CloudSkyLiteGuiStyle.DrawAccentButton(
                    CloudSkyLiteLoc.Tr("一键发布 VRChat 天空材质", "VRChat 空マテリアルを公開", "Publish VRChat Sky Material"),
                    CloudSkyLiteGuiStyle.AccentPrimary, 26f, btnW))
                {
                    PublishVrchatSkyMaterial();
                }
                GUILayout.Space(10f);
            }
            GUILayout.Space(6f);
            EditorGUILayout.EndVertical();
        }

        private void PublishVrchatSkyMaterial()
        {
            SetCloudAnimPlayback(false);
            solarPlaying = false;

            Material preSky = RenderSettings.skybox;
            CloudSkyLiteAssets assets = CloudSkyLiteBaker.LoadExistingOrBake(targetMaterial);
            string publishPath = CloudSkyLiteBaker.GetScenePublishMaterialPath();
            Material published = CloudSkyLiteBaker.CreateOrUpdateSceneMaterial(assets, publishPath, targetMaterial);

            if (published.HasProperty("_UseCloudPaint") && published.GetFloat("_UseCloudPaint") > 0.5f)
            {
                Texture2D srcPaint = targetMaterial.GetTexture("_Cloud25DPaintTex") as Texture2D;
                if (srcPaint != null && srcPaint.isReadable)
                {
                    string paintCopyPath = publishPath.Replace("_SkyLite.mat", "_CloudPaint.png");
                    string legacyAssetCopy = publishPath.Replace("_SkyLite.mat", "_CloudPaint.asset");
                    if (File.Exists(Path.GetFullPath(legacyAssetCopy)))
                        AssetDatabase.DeleteAsset(legacyAssetCopy);
                    Texture2D savedCopy = CloudSkyLiteBaker.SaveUncompressedLinearPng(
                        srcPaint, paintCopyPath, TextureWrapMode.Clamp, true, false);
                    published.SetTexture("_Cloud25DPaintTex", savedCopy);
                    CloudSkyLiteBaker.SyncKeywords(published);
                }
            }

            if (preSky != published)
                previousPublishedSkybox = preSky;

            targetMaterial = published;
            RenderSettings.skybox = published;
            CloudSkyLiteBaker.SyncSceneLightingForTime(published, published.GetFloat("_TimeOfDay"));
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(published);
            SceneView.RepaintAll();
        }

        // =====================================================================
        // 预设应用、新建/另存材质与带 ↺ 重置按钮的控件绘制辅助
        // =====================================================================
        private void ApplyCorePreset(int index)
        {
            Undo.RecordObject(targetMaterial, "Apply CloudSkyLite Preset");
            selectedPresetIndex = index;

            targetMaterial.SetFloat("_StarFeature", 1f);
            targetMaterial.SetFloat("_AuroraFeature", 1f);
            targetMaterial.SetFloat("_StarsEnabled", 1f);
            targetMaterial.SetFloat("_GalaxyEnabled", 1f);
            targetMaterial.SetFloat("_MoonEnabled", 1f);
            targetMaterial.SetFloat("_AutoOppositeMoon", 1f);
            targetMaterial.SetFloat("_HighClouds", 1f);
            targetMaterial.SetFloat("_AuroraEnabled", 0f);
            targetMaterial.SetFloat("_RainbowEnabled", 0f);
            targetMaterial.SetFloat("_UseCloudPaint", 0f);
            targetMaterial.SetFloat("_Exposure", 0.78f);
            targetMaterial.SetFloat("_TwilightBlueClarity", 0.60f);
            targetMaterial.SetFloat("_SkyBlueShadowTint", 0.34f);
            targetMaterial.SetFloat("_CloudBase", 680f);
            targetMaterial.SetFloat("_CloudThickness", 1080f);
            targetMaterial.SetFloat("_CloudScale", 12000f);
            targetMaterial.SetFloat("_DetailScale", 1180f);
            targetMaterial.SetFloat("_DetailStrength", 1.22f);
            targetMaterial.SetFloat("_DetailVerticalShift", 0.65f);
            targetMaterial.SetFloat("_ErosionPower", 3.0f);
            targetMaterial.SetFloat("_CloudExtinction", 1.85f);
            targetMaterial.SetFloat("_SoftRimWidth", 0.20f);
            targetMaterial.SetFloat("_BillowPlumpness", 0.12f);
            targetMaterial.SetFloat("_CloudSteps", 20f);
            targetMaterial.SetFloat("_MoonIntensity", 0.068f);
            targetMaterial.SetFloat("_MoonCloudIntensity", 1.65f);
            targetMaterial.SetFloat("_StarCloudIntensity", 1.15f);

            float hour = 15.0f;
            switch (index)
            {
                case 0: // 晴朗蓝天
                    hour = 14.2f;
                    targetMaterial.SetFloat("_CloudCoverage", 0.0f);
                    targetMaterial.SetFloat("_HighCloudCoverage", 0.14f);
                    targetMaterial.SetFloat("_HighCloudOpacity", 0.12f);
                    break;
                case 1: // 晴空积云
                    hour = 15.0f;
                    targetMaterial.SetFloat("_CloudCoverage", 3.8f);
                    targetMaterial.SetFloat("_HighCloudCoverage", 0.35f);
                    targetMaterial.SetFloat("_HighCloudOpacity", 0.22f);
                    targetMaterial.SetFloat("_HighCloudStyle", 0f);
                    break;
                case 2: // 绯红晚霞
                    hour = 18.01f;
                    targetMaterial.SetFloat("_CloudCoverage", 3.8f);
                    targetMaterial.SetFloat("_HighCloudCoverage", 0.56f);
                    targetMaterial.SetFloat("_HighCloudOpacity", 0.30f);
                    targetMaterial.SetFloat("_HighCloudStyle", 0f);
                    targetMaterial.SetFloat("_HighCloudLightResponse", 1.30f);
                    targetMaterial.SetFloat("_TwilightBlueClarity", 0.32f);
                    targetMaterial.SetFloat("_Exposure", 0.98f);
                    break;
                case 3: // 清澈蓝调
                    hour = 18.13f;
                    targetMaterial.SetFloat("_CloudCoverage", 2.8f);
                    targetMaterial.SetFloat("_HighCloudCoverage", 0.36f);
                    targetMaterial.SetFloat("_HighCloudOpacity", 0.16f);
                    targetMaterial.SetFloat("_TwilightBlueClarity", 0.88f);
                    targetMaterial.SetFloat("_SkyBlueShadowTint", 0.76f);
                    targetMaterial.SetFloat("_Exposure", 0.96f);
                    break;
                case 4: // 极光星夜
                    hour = 23.2f;
                    targetMaterial.SetFloat("_CloudCoverage", 1.8f);
                    targetMaterial.SetFloat("_HighCloudCoverage", 0.14f);
                    targetMaterial.SetFloat("_HighCloudOpacity", 0.12f);
                    targetMaterial.SetFloat("_AuroraEnabled", 1f);
                    targetMaterial.SetFloat("_AuroraIntensity", 0.62f);
                    targetMaterial.SetFloat("_AuroraDistance", 215000f);
                    targetMaterial.SetFloat("_AuroraWidth", 2200f);
                    targetMaterial.SetFloat("_AuroraLayers", 2f);
                    targetMaterial.SetFloat("_AuroraSamples", 36f);
                    targetMaterial.SetFloat("_Exposure", 0.92f);
                    break;
                case 5: // 雨后双虹
                    hour = 16.45f;
                    targetMaterial.SetFloat("_CloudCoverage", 4.2f);
                    targetMaterial.SetFloat("_HighCloudCoverage", 0.40f);
                    targetMaterial.SetFloat("_HighCloudOpacity", 0.22f);
                    targetMaterial.SetFloat("_RainbowEnabled", 1f);
                    targetMaterial.SetFloat("_RainbowIntensity", 0.95f);
                    targetMaterial.SetFloat("_SecondaryRainbowIntensity", 0.38f);
                    break;
            }

            CloudSkyLiteBaker.SyncKeywords(targetMaterial);
            if (RenderSettings.skybox == null || RenderSettings.skybox.shader == null
                || RenderSettings.skybox.shader.name == CloudSkyLiteBaker.MainShaderName)
            {
                RenderSettings.skybox = targetMaterial;
            }
            CloudSkyLiteBaker.SyncSceneLightingForTime(targetMaterial, hour);
            EditorUtility.SetDirty(targetMaterial);
            SceneView.RepaintAll();
        }

        private void CreateNewMaterialAsset()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                CloudSkyLiteLoc.Tr("新建 CloudSkyLite 天空材质", "新規 CloudSkyLite マテリアル", "New CloudSkyLite Material"),
                "NewCloudSkyLite", "mat", "", CloudSkyLiteBaker.Root);
            if (string.IsNullOrEmpty(path)) return;
            CloudSkyLiteAssets assets = CloudSkyLiteBaker.LoadExistingOrBake(targetMaterial);
            targetMaterial = CloudSkyLiteBaker.CreateOrUpdateSceneMaterial(assets, path, null);
            ApplyCorePreset(1);
            AssetDatabase.SaveAssets();
        }

        private void CloneCurrentMaterialAsset()
        {
            if (!HasValidMaterial) return;
            string path = EditorUtility.SaveFilePanelInProject(
                CloudSkyLiteLoc.Tr("另存 CloudSkyLite 材质预设", "プリセットを別名保存", "Clone CloudSkyLite Preset"),
                targetMaterial.name + "_Copy", "mat", "", CloudSkyLiteBaker.Root);
            if (string.IsNullOrEmpty(path)) return;
            CloudSkyLiteAssets assets = CloudSkyLiteBaker.LoadExistingOrBake(targetMaterial);
            targetMaterial = CloudSkyLiteBaker.CreateOrUpdateSceneMaterial(assets, path, targetMaterial);
            AssetDatabase.SaveAssets();
        }

        private static void FocusGroundObserverView()
        {
            SceneView sv = SceneView.lastActiveSceneView;
            if (sv == null) return;
            sv.LookAtDirect(new Vector3(0f, 2.2f, -10f) + Quaternion.Euler(-15f, 22f, 0f) * Vector3.forward * 5f,
                Quaternion.Euler(-15f, 22f, 0f), 5f);
            sv.Repaint();
        }

        private void DrawWindSpeedSlider()
        {
            if (!targetMaterial.HasProperty("_Wind")) return;
            Vector4 wind = targetMaterial.GetVector("_Wind");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                float next = EditorGUILayout.Slider(CloudSkyLiteLoc.Tr("云层风速 (m/s)", "風速 (m/s)", "Wind Speed (m/s)"), wind.z, 0f, 80f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Edit Wind Speed");
                    wind.z = next;
                    targetMaterial.SetVector("_Wind", wind);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawResetButton())
                {
                    Undo.RecordObject(targetMaterial, "Reset Wind Speed");
                    wind.z = 16f;
                    targetMaterial.SetVector("_Wind", wind);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                    SceneView.RepaintAll();
                }
            }
        }

        private void DrawFloatProp(string prop, string label, float min, float max, float defaultVal)
        {
            if (!targetMaterial.HasProperty(prop)) return;
            float val = targetMaterial.GetFloat(prop);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                float next = EditorGUILayout.Slider(label, val, min, max);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Edit " + prop);
                    targetMaterial.SetFloat(prop, next);
                    selectedPresetIndex = -1;
                    EditorUtility.SetDirty(targetMaterial);
                    if (prop == "_CloudCoverage" || prop == "_CloudScale" || prop == "_EvolutionSpeed")
                        CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawResetButton())
                {
                    Undo.RecordObject(targetMaterial, "Reset " + prop);
                    targetMaterial.SetFloat(prop, defaultVal);
                    EditorUtility.SetDirty(targetMaterial);
                    if (prop == "_CloudCoverage" || prop == "_CloudScale" || prop == "_EvolutionSpeed")
                        CloudSkyLiteBaker.SyncGroundCloudShadowCookie(targetMaterial);
                    SceneView.RepaintAll();
                }
            }
        }

        private void DrawIntProp(string prop, string label, int min, int max, int defaultVal)
        {
            if (!targetMaterial.HasProperty(prop)) return;
            int val = Mathf.RoundToInt(targetMaterial.GetFloat(prop));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                int next = EditorGUILayout.IntSlider(label, val, min, max);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Edit " + prop);
                    targetMaterial.SetFloat(prop, next);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawResetButton())
                {
                    Undo.RecordObject(targetMaterial, "Reset " + prop);
                    targetMaterial.SetFloat(prop, defaultVal);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
            }
        }

        private void DrawEnumPopup(string prop, string label, string[] options, int defaultVal)
        {
            if (!targetMaterial.HasProperty(prop)) return;
            int cur = Mathf.Clamp(Mathf.RoundToInt(targetMaterial.GetFloat(prop)), 0, options.Length - 1);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                int next = EditorGUILayout.Popup(label, cur, options);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Edit " + prop);
                    targetMaterial.SetFloat(prop, next);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawResetButton())
                {
                    Undo.RecordObject(targetMaterial, "Reset " + prop);
                    targetMaterial.SetFloat(prop, defaultVal);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
            }
        }

        private void DrawToggleProp(string prop, string label, bool syncKeywords)
        {
            if (!targetMaterial.HasProperty(prop)) return;
            bool val = targetMaterial.GetFloat(prop) > 0.5f;
            EditorGUI.BeginChangeCheck();
            bool next = EditorGUILayout.Toggle(label, val);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(targetMaterial, "Toggle " + prop);
                targetMaterial.SetFloat(prop, next ? 1f : 0f);
                if (syncKeywords)
                {
                    if (prop == "_AuroraEnabled" && next) targetMaterial.SetFloat("_AuroraFeature", 1f);
                    if ((prop == "_StarsEnabled" || prop == "_GalaxyEnabled") && next) targetMaterial.SetFloat("_StarFeature", 1f);
                    CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                }
                EditorUtility.SetDirty(targetMaterial);
                SceneView.RepaintAll();
            }
        }

        private void DrawColorProp(string prop, string label, Color defaultCol, bool hdr)
        {
            if (!targetMaterial.HasProperty(prop)) return;
            Color val = targetMaterial.GetColor(prop);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                Color next = EditorGUILayout.ColorField(new GUIContent(label), val, true, false, hdr);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Edit " + prop);
                    targetMaterial.SetColor(prop, next);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawResetButton())
                {
                    Undo.RecordObject(targetMaterial, "Reset " + prop);
                    targetMaterial.SetColor(prop, defaultCol);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }
            }
        }
    }
}
