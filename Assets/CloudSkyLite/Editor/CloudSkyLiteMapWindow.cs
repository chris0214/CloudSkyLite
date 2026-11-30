using System;
using UnityEditor;
using UnityEngine;

namespace CloudSkyLite.Editor
{
    /// <summary>
    /// 类游戏「按 M 打开大地图」交互控制器（复用于 Studio 内嵌大视口与独立可缩放天穹战术云图窗口）：
    /// - 鼠标滚轮：围绕光标无级缩放 (1.0x ~ 16.0x)
    /// - Shift + 滚轮（或 [ / ] 键）：实时调节画笔半径
    /// - 鼠标右键 / 中键拖拽（或按住 Space + 左键拖拽）：自由平移地图
    /// - 左键点击 / 涂抹：512×512 多瓣自然碎云笔刷 / 平滑圆笔刷实时绘制（<0.05ms 局部刷新）
    /// - 右下角鹰眼小地图（放大时自动显示，支持点击拖拽跳转，与右上角模式条零重叠）+ 左下角动态真实米制比例尺
    /// - 实时显示 ● 我的位置、半透明镜头 FOV 视野扇区、◎ 屏幕正中心落云准星与 50km 地平线边界
    /// </summary>
    [Serializable]
    public sealed class CloudSkyLiteMapController
    {
        public int BrushMode = 2;              // 0:橡皮擦 1:R挖晴空 2:G种积云 3:B堆浓云
        public bool OrganicCloudBrush = true;  // true:多瓣自然花菜碎云笔刷 false:平滑圆笔刷
        public bool NaturalRadarView = true;   // true:拟真天气云图视图 false:原始RGB通道视图
        public float BrushRadius = 0.085f;     // UV 归一化半径 [0.008 .. 0.32]
        public float BrushStrength = 0.68f;    // 单笔浓度 [0.10 .. 1.0]

        public float Zoom = 1.0f;              // 1.0x .. 16.0x
        public Vector2 PanMinUV = Vector2.zero;

        [NonSerialized] private Texture2D displayTex;
        [NonSerialized] private Texture2D lastSourceTex;
        [NonSerialized] private bool lastNaturalMode = true;
        [NonSerialized] private bool displayDirty = true;
        [NonSerialized] private bool isPanning;
        [NonSerialized] private bool isMinimapDragging;
        [NonSerialized] private Rect cachedMapRect;
        [NonSerialized] private int strokeCounter;

        public void MarkDisplayDirty() => displayDirty = true;

        public void Dispose()
        {
            if (displayTex != null)
            {
                UnityEngine.Object.DestroyImmediate(displayTex);
                displayTex = null;
            }
        }

        public void ResetFullDomeView()
        {
            Zoom = 1.0f;
            PanMinUV = Vector2.zero;
        }

        public void FocusUV(Vector2 targetUV, float targetZoom = 3.6f)
        {
            Zoom = Mathf.Clamp(targetZoom, 1.0f, 16.0f);
            float span = 1.0f / Zoom;
            PanMinUV = new Vector2(
                Mathf.Clamp(targetUV.x - span * 0.5f, 0f, 1f - span),
                Mathf.Clamp(targetUV.y - span * 0.5f, 0f, 1f - span));
        }

        private void ZoomAtNormalizedPoint(Vector2 normInRect, float newZoom)
        {
            newZoom = Mathf.Clamp(newZoom, 1.0f, 16.0f);
            float oldSpan = 1.0f / Mathf.Max(Zoom, 1.0f);
            Vector2 anchorUV = PanMinUV + normInRect * oldSpan;
            Zoom = newZoom;
            float newSpan = 1.0f / Zoom;
            PanMinUV = new Vector2(
                Mathf.Clamp(anchorUV.x - normInRect.x * newSpan, 0f, 1f - newSpan),
                Mathf.Clamp(anchorUV.y - normInRect.y * newSpan, 0f, 1f - newSpan));
        }

        private void ClampPan()
        {
            Zoom = Mathf.Clamp(Zoom, 1.0f, 16.0f);
            float span = 1.0f / Zoom;
            PanMinUV.x = Mathf.Clamp(PanMinUV.x, 0f, Mathf.Max(0f, 1f - span));
            PanMinUV.y = Mathf.Clamp(PanMinUV.y, 0f, Mathf.Max(0f, 1f - span));
        }

        public void DrawControlsAndMap(
            Material targetMaterial,
            EditorWindow hostWindow,
            float mapHeight,
            bool showPopoutButton,
            Action onPresetDetached = null)
        {
            if (targetMaterial == null || !targetMaterial.HasProperty("_UseCloudPaint"))
                return;

            EnsureReasonablePaintDefaults(targetMaterial);

            // 顶部可选「弹出按 M 大窗口」横幅按钮
            if (showPopoutButton)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (CloudSkyLiteGuiStyle.DrawAccentButton(
                        CloudSkyLiteLoc.Tr("🗺 打开类游戏可缩放天穹大地图窗口 (快捷键 M / Alt+M)", "🗺 ズーム対応・大型スカイマップを開く (M / Alt+M)", "🗺 Open Zoomable Tactical Sky Map Window (M / Alt+M)"),
                        CloudSkyLiteGuiStyle.AccentGold, 26f))
                    {
                        CloudSkyLiteMapWindow.OpenOrFocus(targetMaterial);
                    }
                }
                GUILayout.Space(4f);
            }

            // 1. 启用开关 + 映射模式 + 自然边缘羽化 + 覆盖范围与中心对齐
            bool paintOn = targetMaterial.GetFloat("_UseCloudPaint") > 0.5f;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                bool nextPaintOn = EditorGUILayout.ToggleLeft(
                    CloudSkyLiteLoc.Tr("启用手绘云图控制", "手描き雲マップを有効化", "Enable Cloud Paint"),
                    paintOn, EditorStyles.boldLabel, GUILayout.Width(148f));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(targetMaterial, "Toggle CloudSkyLite Paint");
                    if (nextPaintOn)
                        CloudSkyLiteBaker.EnsureCloudPaintTexture(targetMaterial);
                    targetMaterial.SetFloat("_UseCloudPaint", nextPaintOn ? 1f : 0f);
                    CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                    EditorUtility.SetDirty(targetMaterial);
                    SceneView.RepaintAll();
                }

                bool nextOrganic = GUILayout.Toggle(
                    OrganicCloudBrush,
                    CloudSkyLiteLoc.Content(
                        "☁ 自然碎云笔刷",
                        "☁ 自然な積雲ブラシ",
                        "☁ Organic Cloud Brush",
                        CloudSkyLiteLoc.Tr("勾选后每一笔自动生成多瓣不规则花菜碎云簇，告别生硬圆圈感", "ストロークごとに自然な積雲の凹凸を生成します", "Stamps multi-lobe organic cumulus shapes instead of plain circles")),
                    "Button", GUILayout.Height(20f));
                OrganicCloudBrush = nextOrganic;

                bool nextRadarView = GUILayout.Toggle(
                    NaturalRadarView,
                    CloudSkyLiteLoc.Content(
                        NaturalRadarView ? "🗺 拟真云图" : "🎨 RGB通道",
                        NaturalRadarView ? "🗺 雲マップ表示" : "🎨 RGBチャンネル",
                        NaturalRadarView ? "🗺 Cloud Map" : "🎨 Raw RGB",
                        CloudSkyLiteLoc.Tr("切换类游戏拟真天气雷达视图或底层原始 RGB 遮罩视图", "ゲーム風ウェザーマップ表示とRGBマスク表示を切り替えます", "Switch between natural tactical weather map and raw RGB mask")),
                    "Button", GUILayout.Height(20f), GUILayout.Width(92f));
                if (nextRadarView != NaturalRadarView)
                {
                    NaturalRadarView = nextRadarView;
                    displayDirty = true;
                }
            }

            Camera activeCam = GetActiveObserverCamera();
            Vector3 camPosWS = activeCam != null ? activeCam.transform.position : new Vector3(0f, 2.2f, -10f);
            Vector3 camFwdWS = activeCam != null ? activeCam.transform.forward : new Vector3(0.36f, 0.27f, 0.89f).normalized;

            Texture2D paintTex = CloudSkyLiteBaker.EnsureCloudPaintTexture(targetMaterial);
            Vector4 pVec = targetMaterial.GetVector("_CloudPaintParams");
            int projMode = targetMaterial.HasProperty("_CloudPaintProjection")
                ? Mathf.Clamp(Mathf.RoundToInt(targetMaterial.GetFloat("_CloudPaintProjection")), 0, 1)
                : 0;
            float feather = targetMaterial.HasProperty("_CloudPaintFeather")
                ? targetMaterial.GetFloat("_CloudPaintFeather")
                : 0.72f;
            bool followWind = targetMaterial.HasProperty("_CloudPaintFollowWind")
                && targetMaterial.GetFloat("_CloudPaintFollowWind") > 0.5f;

            EditorGUI.BeginChangeCheck();
            int nextProjMode = EditorGUILayout.Popup(
                CloudSkyLiteLoc.Tr("地图投影模式", "マップ投影モード", "Map Projection"),
                projMode,
                new[]
                {
                    CloudSkyLiteLoc.Tr("全天穹顶广角 (铺满 360° 地平线 · 推荐)", "全天ドーム広角 (360°地平線まで全域)", "Sky-Dome Horizon (Full 360° Sky)"),
                    CloudSkyLiteLoc.Tr("传统世界平面 (按米等比正交)", "ワールド平面 (メートル等倍)", "Linear World XZ (Uniform Meters)")
                });

            float opacity = EditorGUILayout.Slider(
                CloudSkyLiteLoc.Tr("手绘干预权重", "手描き適用強度", "Paint Opacity"), pVec.w, 0f, 1f);

            float nextFeather = EditorGUILayout.Slider(
                CloudSkyLiteLoc.Tr("云边自然碎化羽化", "雲縁の自然なほつれ", "Natural Edge Breakup"), feather, 0f, 1f);

            float worldSpan;
            using (new EditorGUILayout.HorizontalScope())
            {
                worldSpan = EditorGUILayout.Slider(
                    CloudSkyLiteLoc.Tr("地图覆盖直径 (m)", "カバー直径 (m)", "World Span (m)"),
                    Mathf.Clamp(pVec.z, 10000f, 160000f), 10000f, 160000f);
                if (CloudSkyLiteGuiStyle.DrawResetButton())
                {
                    worldSpan = CloudSkyLiteBaker.DefaultPaintSpanMeters;
                    GUI.changed = true;
                }
            }

            Vector2 centerXZ = new Vector2(pVec.x, pVec.y);
            using (new EditorGUILayout.HorizontalScope())
            {
                centerXZ = EditorGUILayout.Vector2Field(
                    CloudSkyLiteLoc.Tr("地图中心 XZ (m)", "中心座標 XZ (m)", "Center XZ (m)"), centerXZ);
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(new GUIContent(
                    CloudSkyLiteLoc.Tr("📍中心对齐我", "📍現在地を中心へ", "📍Center On Me"),
                    CloudSkyLiteLoc.Tr("将画板世界中心对齐到当前镜头所在的 XZ 坐标", "マップ中心を現在のカメラ位置に合わせます", "Snap map world center XZ to active camera")), 20f))
                {
                    centerXZ = new Vector2(Mathf.Round(camPosWS.x), Mathf.Round(camPosWS.z));
                    GUI.changed = true;
                }
                bool nextWind = GUILayout.Toggle(followWind,
                    CloudSkyLiteLoc.Content("随风飘", "風移動", "Wind",
                        CloudSkyLiteLoc.Tr("开启后手绘云区随风移动；关闭则稳固停留在指定天空方位", "有効時は風で流れ、無効時は指定方位に固定されます", "Drift painted clouds with wind")),
                    "Button", GUILayout.Height(20f), GUILayout.Width(58f));
                if (nextWind != followWind)
                {
                    followWind = nextWind;
                    GUI.changed = true;
                }
            }

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(targetMaterial, "Edit CloudSkyLite Map Settings");
                if (targetMaterial.HasProperty("_CloudPaintProjection"))
                    targetMaterial.SetFloat("_CloudPaintProjection", nextProjMode);
                if (targetMaterial.HasProperty("_CloudPaintFeather"))
                    targetMaterial.SetFloat("_CloudPaintFeather", nextFeather);
                if (targetMaterial.HasProperty("_CloudPaintFollowWind"))
                    targetMaterial.SetFloat("_CloudPaintFollowWind", followWind ? 1f : 0f);
                targetMaterial.SetVector("_CloudPaintParams", new Vector4(centerXZ.x, centerXZ.y, worldSpan, opacity));
                CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                EditorUtility.SetDirty(targetMaterial);
                SceneView.RepaintAll();
            }

            bool domeMode = nextProjMode == 0;

            // 2. 画笔选择与大小/浓度滑杆
            GUILayout.Space(3f);
            BrushMode = GUILayout.SelectionGrid(BrushMode, CloudSkyLiteLoc.PaintBrushLabels(), 4);
            using (new EditorGUILayout.HorizontalScope())
            {
                BrushRadius = EditorGUILayout.Slider(
                    CloudSkyLiteLoc.Tr("画笔半径 (Shift+滚轮)", "ブラシ半径 (Shift+ホイール)", "Brush Size (Shift+Wheel)"),
                    BrushRadius, 0.008f, 0.32f);
                BrushStrength = EditorGUILayout.Slider(
                    CloudSkyLiteLoc.Tr("单笔浓度", "ブラシ濃度", "Strength"),
                    BrushStrength, 0.10f, 1.0f);
            }

            // 计算相机位置 UV 与视线落云点 ◎ UV
            float cloudBase = targetMaterial.HasProperty("_CloudBase") ? targetMaterial.GetFloat("_CloudBase") : 680f;
            float cloudThick = targetMaterial.HasProperty("_CloudThickness") ? targetMaterial.GetFloat("_CloudThickness") : 1080f;
            float maxCloudDist = targetMaterial.HasProperty("_MaxCloudDistance") ? targetMaterial.GetFloat("_MaxCloudDistance") : 50000f;
            float midCloudAlt = cloudBase + cloudThick * 0.32f;

            Vector2 camXZ = new Vector2(camPosWS.x, camPosWS.z);
            Vector2 camUV = CloudSkyLiteBaker.WorldXZToPaintUV(camXZ, centerXZ, worldSpan, domeMode);
            bool camInsideCanvas = camUV.x >= 0f && camUV.x <= 1f && camUV.y >= 0f && camUV.y <= 1f;

            CloudSkyLiteBaker.TryIntersectCloudShellXZ(camPosWS, camFwdWS, midCloudAlt, maxCloudDist,
                out Vector2 hitWorldXZ, out float hitDistM, out bool directSkyHit);
            Vector2 hitUV = CloudSkyLiteBaker.WorldXZToPaintUV(hitWorldXZ, centerXZ, worldSpan, domeMode);
            Color activeBrushTargetCol = GetPaintBrushColor(BrushMode);

            // 3. 快捷操作栏
            using (new EditorGUILayout.HorizontalScope())
            {
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("清空地图", "クリア", "Clear"), 21f) && paintTex != null)
                {
                    Undo.RegisterCompleteObjectUndo(paintTex, "Clear Cloud Paint");
                    CloudSkyLiteBaker.ClearCloudPaintTexture(paintTex);
                    displayDirty = true;
                    CloudSkyLiteBaker.SaveCloudPaintTextureToDisk(paintTex);
                    CloudSkyLiteBaker.NotifyCloudPaintChanged(paintTex, null);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(new GUIContent(
                    CloudSkyLiteLoc.Tr("🌤 铺满全天积云", "🌤 全天に積雲配置", "🌤 Fill Full Sky"),
                    CloudSkyLiteLoc.Tr("一键在 360° 全天空至地平线铺满自然积云群，随后可用红笔自由挖晴空窗", "全天360°地平線まで自然な積雲を配置します", "Fill full 360° sky dome with natural cumulus")), 21f) && paintTex != null)
                {
                    Undo.RegisterCompleteObjectUndo(paintTex, "Fill Full Sky Cumulus");
                    Undo.RecordObject(targetMaterial, "Enable Full Sky Paint");
                    FillOrganicFullSkyCumulus(paintTex);
                    displayDirty = true;
                    targetMaterial.SetFloat("_UseCloudPaint", 1f);
                    CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SaveCloudPaintTextureToDisk(paintTex);
                    CloudSkyLiteBaker.NotifyCloudPaintChanged(paintTex, null);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(new GUIContent(
                    CloudSkyLiteLoc.Tr("🎯 往视线◎盖一笔", "🎯 視線中央◎に描く", "🎯 Stamp At ◎"),
                    CloudSkyLiteLoc.Tr("直接往当前屏幕正中心盯着的天空准星 ◎ 处盖一笔", "現在のカメラ視線中央◎にスタンプします", "Stamp directly at screen-center look reticle ◎")), 21f) && paintTex != null)
                {
                    Undo.RegisterCompleteObjectUndo(paintTex, "Stamp At View Center");
                    Undo.RecordObject(targetMaterial, "Enable Paint At View Center");
                    Vector2 clampedHitUV = new Vector2(Mathf.Clamp01(hitUV.x), Mathf.Clamp01(hitUV.y));
                    RectInt dirty = CloudSkyLiteBaker.StampCloudPaintRadialBrush(
                        paintTex, clampedHitUV, BrushRadius, BrushStrength, activeBrushTargetCol, OrganicCloudBrush, ++strokeCounter * 1.37f);
                    CloudSkyLiteBaker.SyncTacticalMapDisplayTexture(paintTex, ref displayTex, NaturalRadarView, dirty);
                    targetMaterial.SetFloat("_UseCloudPaint", 1f);
                    CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SaveCloudPaintTextureToDisk(paintTex);
                    CloudSkyLiteBaker.NotifyCloudPaintChanged(paintTex, dirty);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("示例：破云晴空窗", "例：晴天の穴", "Demo: Skylight"), 21f) && paintTex != null)
                {
                    Undo.RegisterCompleteObjectUndo(paintTex, "Demo Skylight");
                    Undo.RecordObject(targetMaterial, "Demo Skylight");
                    CloudSkyLiteBaker.ClearCloudPaintTexture(paintTex);
                    Vector2 clampedHitUV = new Vector2(Mathf.Clamp(hitUV.x, 0.08f, 0.92f), Mathf.Clamp(hitUV.y, 0.08f, 0.92f));
                    CloudSkyLiteBaker.StampCloudPaintRadialBrush(paintTex, clampedHitUV, 0.18f, 1.0f, new Color(1f, 0f, 0f, 1f), true, 3.1f);
                    displayDirty = true;
                    targetMaterial.SetFloat("_CloudCoverage", 7.2f);
                    targetMaterial.SetFloat("_UseCloudPaint", 1f);
                    CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SaveCloudPaintTextureToDisk(paintTex);
                    CloudSkyLiteBaker.NotifyCloudPaintChanged(paintTex, null);
                    SceneView.RepaintAll();
                }
                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(CloudSkyLiteLoc.Content("示例：孤立积云岛", "例：孤立積雲", "Demo: Cloud Island"), 21f) && paintTex != null)
                {
                    Undo.RegisterCompleteObjectUndo(paintTex, "Demo Hero Island");
                    Undo.RecordObject(targetMaterial, "Demo Hero Island");
                    CloudSkyLiteBaker.ClearCloudPaintTexture(paintTex);
                    Vector2 clampedHitUV = new Vector2(Mathf.Clamp(hitUV.x, 0.08f, 0.92f), Mathf.Clamp(hitUV.y, 0.08f, 0.92f));
                    CloudSkyLiteBaker.StampCloudPaintRadialBrush(paintTex, clampedHitUV, 0.15f, 1.0f, new Color(0f, 1f, 0f, 1f), true, 7.4f);
                    displayDirty = true;
                    targetMaterial.SetFloat("_CloudCoverage", 0.0f);
                    targetMaterial.SetFloat("_UseCloudPaint", 1f);
                    CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                    EditorUtility.SetDirty(targetMaterial);
                    CloudSkyLiteBaker.SaveCloudPaintTextureToDisk(paintTex);
                    CloudSkyLiteBaker.NotifyCloudPaintChanged(paintTex, null);
                    SceneView.RepaintAll();
                }
            }

            if (paintTex == null)
                return;

            if (lastSourceTex != paintTex || lastNaturalMode != NaturalRadarView || displayTex == null || displayDirty)
            {
                CloudSkyLiteBaker.SyncTacticalMapDisplayTexture(paintTex, ref displayTex, NaturalRadarView, null);
                lastSourceTex = paintTex;
                lastNaturalMode = NaturalRadarView;
                displayDirty = false;
            }

            ClampPan();
            float viewSpanUV = 1.0f / Zoom;

            // 4. 实时遥测状态栏（固定单控件，保证 Layout / Repaint 零错位）
            GUILayout.Space(4f);
            float yawDeg = Mathf.Repeat(Mathf.Atan2(camFwdWS.x, camFwdWS.z) * Mathf.Rad2Deg, 360f);
            float elevDeg = Mathf.Asin(Mathf.Clamp(camFwdWS.y, -1f, 1f)) * Mathf.Rad2Deg;
            string compassStr = FormatCompassHeading(yawDeg);
            string posLine = camInsideCanvas
                ? $"<color=#38BDF8>● {CloudSkyLiteLoc.Tr("我的位置", "現在地", "My Pos")}:</color> ({camPosWS.x:F0}m, {camPosWS.z:F0}m)"
                : $"<color=#F59E0B>▲ {CloudSkyLiteLoc.Tr("镜头超出地图范围，请点 [📍中心对齐我]", "カメラが範囲外です。[📍現在地を中心へ]を押してください", "Camera outside map! Click [📍Center On Me]")}</color>";
            string lookLine = $"<color=#FBBF24>◎ {CloudSkyLiteLoc.Tr("视线落云点", "視線中央の雲位置", "Look Hit")}:</color> {compassStr} {yawDeg:F0}° · {(hitDistM * 0.001f):F1}km ({CloudSkyLiteLoc.Tr("仰角", "仰角", "Elev")} {elevDeg:+0;-0;0}°)";

            Event e = Event.current;
            string cursorLine;
            if (cachedMapRect.width > 20f && cachedMapRect.Contains(e.mousePosition))
            {
                Vector2 normMouse = new Vector2(
                    Mathf.Clamp01((e.mousePosition.x - cachedMapRect.xMin) / cachedMapRect.width),
                    Mathf.Clamp01(1f - (e.mousePosition.y - cachedMapRect.yMin) / cachedMapRect.height));
                Vector2 hoverUV = PanMinUV + normMouse * viewSpanUV;
                Vector2 hoverWorldXZ = CloudSkyLiteBaker.PaintUVToWorldXZ(hoverUV, centerXZ, worldSpan, domeMode);
                float hoverDistKm = Vector2.Distance(hoverWorldXZ, camXZ) * 0.001f;
                cursorLine = $"🔍 <color=#A5F3FC>{Zoom:F1}x</color>  |  🖌 XZ ({hoverWorldXZ.x:F0}m, {hoverWorldXZ.y:F0}m) · {CloudSkyLiteLoc.Tr("距我", "現在地から", "Dist")} {hoverDistKm:F2} km  |  <color=#94A3B8>{CloudSkyLiteLoc.Tr("滚轮:缩放 · 右键/中键:拖图 · Shift+滚轮:笔刷 · F:定位我 · R:全局", "ホイール:ズーム · 右/中ドラッグ:移動 · F:現在地 · R:全体", "Wheel:Zoom · RMB/MMB:Pan · Shift+Wheel:Brush · F:Me · R:Reset")}</color>";
            }
            else
            {
                cursorLine = $"🔍 <color=#A5F3FC>{Zoom:F1}x</color>  |  <color=#94A3B8>{CloudSkyLiteLoc.Tr("左键:涂抹 · 右键/中键拖拽:平移地图 · 滚轮:围绕光标缩放(1x~16x) · Shift+滚轮:调笔刷 · F:定位我 · G:聚焦视线◎ · R:看全天", "左ドラッグ:描画 · 右/中ドラッグ:移動 · ホイール:ズーム(1x~16x) · Shift+ホイール:ブラシサイズ · F:現在地 · R:全体", "LMB:Paint · RMB/MMB:Pan · Wheel:Zoom(1x~16x) · Shift+Wheel:Brush · F:Focus Me · G:Focus ◎ · R:Full Sky")}</color>";
            }
            CloudSkyLiteGuiStyle.DrawMutedNote(posLine + "    " + lookLine + "\n" + cursorLine);

            // 5. 大号可缩放战术天穹地图主视口（正方形居中或自适应铺满）
            GUILayout.Space(4f);
            Rect outerRow = GUILayoutUtility.GetRect(220f, 4096f, mapHeight, mapHeight, GUILayout.ExpandWidth(true), GUILayout.Height(mapHeight));
            float side = Mathf.Min(outerRow.width, outerRow.height);
            Rect mapRect = new Rect(
                Mathf.Round(outerRow.center.x - side * 0.5f),
                Mathf.Round(outerRow.y),
                Mathf.Round(side),
                Mathf.Round(side));
            if (e.type == EventType.Repaint)
                cachedMapRect = mapRect;

            // 外边框与 GPU 硬件裁剪缩放纹理
            EditorGUI.DrawRect(new Rect(mapRect.x - 1f, mapRect.y - 1f, mapRect.width + 2f, mapRect.height + 2f), new Color(0.24f, 0.34f, 0.48f, 0.95f));
            GUI.DrawTextureWithTexCoords(mapRect, displayTex != null ? displayTex : paintTex, new Rect(PanMinUV.x, PanMinUV.y, viewSpanUV, viewSpanUV), false);

            // 顶部地图内嵌悬浮 HUD 按钮区 & 右下角鹰眼小地图区（移至右下角，任何宽度下与顶栏缩放条 100% 零重叠！）
            bool compactHud = mapRect.width < 340f;
            float hudW = Mathf.Min(mapRect.width - 16f, compactHud ? 266f : 314f);
            Rect hudBarRect = new Rect(mapRect.x + 8f, mapRect.y + 8f, hudW, 22f);
            bool showMinimap = Zoom > 1.12f && mapRect.width >= 260f;
            float miniSize = Mathf.Clamp(mapRect.width * 0.20f, 68f, 96f);
            Rect minimapRect = showMinimap
                ? new Rect(mapRect.xMax - miniSize - 8f, mapRect.yMax - miniSize - 8f, miniSize, miniSize)
                : Rect.zero;

            bool overHudButtons = hudBarRect.Contains(e.mousePosition);
            bool overMinimap = showMinimap && minimapRect.Contains(e.mousePosition);
            bool mouseInMap = mapRect.Contains(e.mousePosition);

            // 6. 先绘制地图内部雷达矢量层（硬件裁剪在 mapRect 内，16x 放大依然 1px 锐利！）
            GUI.BeginClip(mapRect);
            {
                float w = mapRect.width;
                float h = mapRect.height;

                Handles.BeginGUI();
                Color prevH = Handles.color;

                // 6a. 动态自适应缩放网格（放大后自动浮现精细子网格，像真正的电子战术海图！）
                int gridDivs = Zoom < 2.2f ? 4 : (Zoom < 5.5f ? 8 : (Zoom < 10f ? 16 : 32));
                Handles.color = new Color(0.55f, 0.75f, 1.0f, 0.07f);
                for (int g = 1; g < gridDivs; ++g)
                {
                    float u = g / (float)gridDivs;
                    if (u >= PanMinUV.x && u <= PanMinUV.x + viewSpanUV)
                    {
                        float px = ((u - PanMinUV.x) / viewSpanUV) * w;
                        Handles.DrawLine(new Vector3(px, 0f, 0f), new Vector3(px, h, 0f));
                    }
                    if (u >= PanMinUV.y && u <= PanMinUV.y + viewSpanUV)
                    {
                        float py = (1f - (u - PanMinUV.y) / viewSpanUV) * h;
                        Handles.DrawLine(new Vector3(0f, py, 0f), new Vector3(w, py, 0f));
                    }
                }

                // 中心十字主轴线 (UV = 0.5, 0.5)
                Vector3 mapCenterPx = UVToMapLocalPx(new Vector2(0.5f, 0.5f), PanMinUV, viewSpanUV, w, h);
                Handles.color = new Color(0.75f, 0.88f, 1f, 0.18f);
                Handles.DrawLine(new Vector3(0f, mapCenterPx.y, 0f), new Vector3(w, mapCenterPx.y, 0f));
                Handles.DrawLine(new Vector3(mapCenterPx.x, 0f, 0f), new Vector3(mapCenterPx.x, h, 0f));

                // 6b. 仰角与 50km 地平线雷达同心环（随 Zoom 精确放大！）
                float r45Px = PaintRadiusZoomedPx(centerXZ, 1150f, worldSpan, domeMode, viewSpanUV, w);
                float r15Px = PaintRadiusZoomedPx(centerXZ, 4300f, worldSpan, domeMode, viewSpanUV, w);
                float rHorizPx = PaintRadiusZoomedPx(centerXZ, maxCloudDist, worldSpan, domeMode, viewSpanUV, w);

                if (domeMode)
                {
                    Handles.color = new Color(0.82f, 0.92f, 1f, 0.22f);
                    Handles.DrawWireDisc(mapCenterPx, Vector3.forward, r45Px);
                    Handles.color = new Color(0.82f, 0.92f, 1f, 0.28f);
                    Handles.DrawWireDisc(mapCenterPx, Vector3.forward, r15Px);
                }
                else
                {
                    Handles.color = new Color(0.82f, 0.92f, 1f, 0.22f);
                    Handles.DrawWireDisc(mapCenterPx, Vector3.forward, (0.25f / viewSpanUV) * w);
                }

                // 50km 地平线边界蓝环
                Handles.color = new Color(0.28f, 0.78f, 1f, 0.65f);
                Handles.DrawWireDisc(mapCenterPx, Vector3.forward, rHorizPx);

                // 6c. 镜头水平视野扇形锥 (FOV Cone)
                Vector3 camLocalPt = UVToMapLocalPx(camUV, PanMinUV, viewSpanUV, w, h);
                float vFov = activeCam != null ? activeCam.fieldOfView : 60f;
                float aspect = activeCam != null ? Mathf.Max(activeCam.aspect, 0.5f) : 1.77f;
                float hFovDeg = Mathf.Clamp(Camera.VerticalToHorizontalFieldOfView(vFov, aspect), 42f, 112f);
                const int fovSegments = 12;
                var arcPts = new Vector3[fovSegments + 1];
                for (int s = 0; s <= fovSegments; ++s)
                {
                    float angDeg = yawDeg + Mathf.Lerp(-hFovDeg * 0.5f, hFovDeg * 0.5f, s / (float)fovSegments);
                    float angRad = angDeg * Mathf.Deg2Rad;
                    Vector2 farXZ = camXZ + new Vector2(Mathf.Sin(angRad), Mathf.Cos(angRad)) * maxCloudDist;
                    Vector2 farUV = CloudSkyLiteBaker.WorldXZToPaintUV(farXZ, centerXZ, worldSpan, domeMode);
                    arcPts[s] = UVToMapLocalPx(farUV, PanMinUV, viewSpanUV, w, h);
                }

                Handles.color = new Color(1f, 0.88f, 0.24f, 0.12f);
                for (int s = 0; s < fovSegments; ++s)
                    Handles.DrawAAConvexPolygon(camLocalPt, arcPts[s], arcPts[s + 1]);

                Handles.color = new Color(1f, 0.88f, 0.24f, 0.68f);
                Handles.DrawLine(camLocalPt, arcPts[0]);
                Handles.DrawLine(camLocalPt, arcPts[fovSegments]);

                // 6d. 屏幕中心落云点准星 ◎ + 瞄准连线
                Vector3 hitLocalPt = UVToMapLocalPx(hitUV, PanMinUV, viewSpanUV, w, h);
                Color hitCol = directSkyHit ? new Color(1f, 0.88f, 0.22f, 0.96f) : new Color(1f, 0.88f, 0.22f, 0.55f);
                Handles.color = new Color(hitCol.r, hitCol.g, hitCol.b, 0.65f);
                Handles.DrawLine(camLocalPt, hitLocalPt);

                Handles.color = new Color(0f, 0f, 0f, 0.82f);
                Handles.DrawWireDisc(hitLocalPt, Vector3.forward, 7.5f);
                Handles.color = hitCol;
                Handles.DrawWireDisc(hitLocalPt, Vector3.forward, 6.2f);
                Handles.DrawSolidDisc(hitLocalPt, Vector3.forward, 2.0f);
                Handles.DrawLine(hitLocalPt + new Vector3(-10f, 0f, 0f), hitLocalPt + new Vector3(-4.5f, 0f, 0f));
                Handles.DrawLine(hitLocalPt + new Vector3(4.5f, 0f, 0f), hitLocalPt + new Vector3(10f, 0f, 0f));
                Handles.DrawLine(hitLocalPt + new Vector3(0f, -10f, 0f), hitLocalPt + new Vector3(0f, -4.5f, 0f));
                Handles.DrawLine(hitLocalPt + new Vector3(0f, 4.5f, 0f), hitLocalPt + new Vector3(0f, 10f, 0f));

                // 6e. 当前位置标记 ● 我（若放大平移后我不在当前视口内，则在视口边缘绘制青色方向追踪箭头！）
                Vector3 clampedCamPt = new Vector3(
                    Mathf.Clamp(camLocalPt.x, 10f, w - 10f),
                    Mathf.Clamp(camLocalPt.y, 10f, h - 10f),
                    0f);
                bool camInCurrentZoomView = Mathf.Abs(camLocalPt.x - clampedCamPt.x) < 1f && Mathf.Abs(camLocalPt.y - clampedCamPt.y) < 1f;
                Color myMarkerCol = camInsideCanvas ? new Color(0.22f, 0.84f, 0.98f, 1f) : new Color(0.98f, 0.65f, 0.15f, 1f);

                Handles.color = new Color(0f, 0f, 0f, 0.90f);
                Handles.DrawSolidDisc(clampedCamPt, Vector3.forward, 7.0f);
                Handles.color = myMarkerCol;
                Handles.DrawSolidDisc(clampedCamPt, Vector3.forward, 5.0f);
                Handles.color = Color.white;
                Handles.DrawSolidDisc(clampedCamPt, Vector3.forward, 2.2f);

                // 6f. 鼠标画笔尺寸实时预览圆环（随 Zoom 精确放大！）
                if (mouseInMap && !overHudButtons && !overMinimap && !isPanning)
                {
                    Vector2 localMouse = e.mousePosition - mapRect.position;
                    float brushRadPx = Mathf.Max((BrushRadius / viewSpanUV) * w, 2.5f);
                    Vector3 mPt = new Vector3(localMouse.x, localMouse.y, 0f);
                    Handles.color = new Color(0f, 0f, 0f, 0.78f);
                    Handles.DrawWireDisc(mPt, Vector3.forward, brushRadPx + 1f);
                    Handles.color = GetPaintBrushPreviewOutlineColor(BrushMode);
                    Handles.DrawWireDisc(mPt, Vector3.forward, brushRadPx);
                    if (OrganicCloudBrush)
                    {
                        Handles.color = new Color(1f, 1f, 1f, 0.25f);
                        Handles.DrawWireDisc(mPt, Vector3.forward, brushRadPx * 1.18f);
                    }
                }

                Handles.color = prevH;
                Handles.EndGUI();

                // 方位标签与圆环度数标注
                DrawShadowedMiniLabel(new Rect(w * 0.5f - 20f, 34f, 48f, 15f), CloudSkyLiteLoc.Tr("北 +Z", "北 +Z", "N +Z"), new Color(0.92f, 0.96f, 1f, 0.85f));
                DrawShadowedMiniLabel(new Rect(w * 0.5f - 20f, h - 18f, 48f, 15f), CloudSkyLiteLoc.Tr("南 -Z", "南 -Z", "S -Z"), new Color(0.92f, 0.96f, 1f, 0.85f));
                DrawShadowedMiniLabel(new Rect(6f, h * 0.5f - 8f, 44f, 15f), CloudSkyLiteLoc.Tr("西 -X", "西 -X", "W -X"), new Color(0.92f, 0.96f, 1f, 0.85f));
                DrawShadowedMiniLabel(new Rect(w - 42f, h * 0.5f - 8f, 42f, 15f), CloudSkyLiteLoc.Tr("东 +X", "東 +X", "E +X"), new Color(0.92f, 0.96f, 1f, 0.85f));

                if (domeMode)
                {
                    float y45 = mapCenterPx.y - r45Px - 14f;
                    if (y45 > 32f && y45 < h - 24f)
                        DrawShadowedMiniLabel(new Rect(Mathf.Clamp(mapCenterPx.x + 4f, 4f, w - 40f), y45, 42f, 14f), "45°", new Color(0.86f, 0.94f, 1f, 0.72f));
                    float y15 = mapCenterPx.y - r15Px - 14f;
                    if (y15 > 32f && y15 < h - 24f)
                        DrawShadowedMiniLabel(new Rect(Mathf.Clamp(mapCenterPx.x + 4f, 4f, w - 40f), y15, 42f, 14f), "15°", new Color(0.86f, 0.94f, 1f, 0.78f));
                    float yHoriz = mapCenterPx.y - rHorizPx + 2f;
                    if (yHoriz > 32f && yHoriz < h - 24f)
                    {
                        string kmTag = $"{maxCloudDist * 0.001f:0}km";
                        DrawShadowedMiniLabel(new Rect(Mathf.Clamp(mapCenterPx.x + 4f, 4f, w - 74f), yHoriz, 74f, 14f),
                            CloudSkyLiteLoc.Tr(kmTag + "地平线", kmTag + "地平線", kmTag + " Horizon"), new Color(0.45f, 0.86f, 1f, 0.92f));
                    }
                }

                string meTag = camInCurrentZoomView
                    ? CloudSkyLiteLoc.Tr("我", "現在地", "Me")
                    : CloudSkyLiteLoc.Tr("◀我", "◀現在地", "◀Me");
                DrawShadowedMiniLabel(
                    new Rect(Mathf.Clamp(clampedCamPt.x + 8f, 4f, w - 44f), Mathf.Clamp(clampedCamPt.y - 8f, 4f, h - 18f), 44f, 15f),
                    meTag, myMarkerCol);
                if (hitLocalPt.x >= 0f && hitLocalPt.x <= w && hitLocalPt.y >= 0f && hitLocalPt.y <= h)
                {
                    DrawShadowedMiniLabel(
                        new Rect(Mathf.Clamp(hitLocalPt.x + 8f, 4f, w - 24f), Mathf.Clamp(hitLocalPt.y - 8f, 4f, h - 18f), 24f, 15f),
                        "◎", hitCol);
                }

                // 6g. 左下角动态真实比例尺 (Dynamic Game-Map Scale Bar!)
                DrawDynamicScaleBar(w, h, centerXZ, worldSpan, domeMode, viewSpanUV);
            }
            GUI.EndClip();

            // 7. 左上角游戏风格悬浮缩放与定位 HUD 条（窄窗自动紧凑排版，不溢出不遮挡）
            EditorGUI.DrawRect(hudBarRect, new Color(0.06f, 0.09f, 0.14f, 0.84f));
            float bx = hudBarRect.x + 4f;
            float by = hudBarRect.y + 2f;
            float zoomW = compactHud ? 34f : 40f;
            DrawShadowedMiniLabel(new Rect(bx, by + 1f, zoomW, 18f), $"{Zoom:F1}x", new Color(0.55f, 0.90f, 1f, 1f));
            bx += zoomW;
            float pmW = compactHud ? 20f : 22f;
            if (GUI.Button(new Rect(bx, by, pmW, 18f), "-", EditorStyles.miniButtonLeft))
            {
                ZoomAtNormalizedPoint(new Vector2(0.5f, 0.5f), Zoom / 1.35f);
                hostWindow?.Repaint();
            }
            bx += pmW;
            if (GUI.Button(new Rect(bx, by, pmW, 18f), "+", EditorStyles.miniButtonRight))
            {
                ZoomAtNormalizedPoint(new Vector2(0.5f, 0.5f), Zoom * 1.35f);
                hostWindow?.Repaint();
            }
            bx += pmW + 4f;
            float meW = compactHud ? 54f : 68f;
            if (GUI.Button(new Rect(bx, by, meW, 18f),
                compactHud ? CloudSkyLiteLoc.Tr("定位(F)", "現在(F)", "Me(F)") : CloudSkyLiteLoc.Tr("📍定位我(F)", "📍現在地(F)", "📍Me (F)"), EditorStyles.miniButton))
            {
                FocusUV(camUV, Mathf.Max(Zoom, 3.6f));
                hostWindow?.Repaint();
            }
            bx += meW + 3f;
            float lookW = compactHud ? 58f : 72f;
            if (GUI.Button(new Rect(bx, by, lookW, 18f),
                compactHud ? CloudSkyLiteLoc.Tr("视线(G)", "視線(G)", "Look(G)") : CloudSkyLiteLoc.Tr("🎯视线◎(G)", "🎯視線◎(G)", "🎯Look◎(G)"), EditorStyles.miniButton))
            {
                FocusUV(hitUV, Mathf.Max(Zoom, 4.0f));
                hostWindow?.Repaint();
            }
            bx += lookW + 3f;
            float resetW = Mathf.Max(38f, hudBarRect.xMax - bx - 4f);
            if (GUI.Button(new Rect(bx, by, resetW, 18f),
                compactHud ? "1x(R)" : CloudSkyLiteLoc.Tr("全局(R)", "全体(R)", "1x (R)"), EditorStyles.miniButton))
            {
                ResetFullDomeView();
                hostWindow?.Repaint();
            }

            // 8. 右上角鹰眼缩略小地图 (Minimap Navigator，当 Zoom > 1.12x 自动浮现)
            if (showMinimap)
            {
                EditorGUI.DrawRect(new Rect(minimapRect.x - 1f, minimapRect.y - 1f, minimapRect.width + 2f, minimapRect.height + 2f), new Color(0.35f, 0.55f, 0.78f, 0.92f));
                GUI.DrawTexture(minimapRect, displayTex != null ? displayTex : paintTex, ScaleMode.StretchToFill, false);

                // 当前视口高亮金框
                Rect vpBox = new Rect(
                    minimapRect.x + PanMinUV.x * minimapRect.width,
                    minimapRect.y + (1f - (PanMinUV.y + viewSpanUV)) * minimapRect.height,
                    viewSpanUV * minimapRect.width,
                    viewSpanUV * minimapRect.height);
                DrawRectOutline(vpBox, new Color(1f, 0.86f, 0.24f, 0.95f), 1.5f);

                // 鹰眼图上的「我」青色圆点
                if (camInsideCanvas)
                {
                    float mx = minimapRect.x + camUV.x * minimapRect.width;
                    float my = minimapRect.y + (1f - camUV.y) * minimapRect.height;
                    EditorGUI.DrawRect(new Rect(mx - 2f, my - 2f, 4f, 4f), new Color(0.22f, 0.86f, 1f, 1f));
                }

                // 点击或拖拽鹰眼小地图直接快速导航！
                if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && (overMinimap || isMinimapDragging))
                {
                    if (e.type == EventType.MouseDown && overMinimap)
                        isMinimapDragging = true;
                    if (isMinimapDragging)
                    {
                        Vector2 miniUV = new Vector2(
                            Mathf.Clamp01((e.mousePosition.x - minimapRect.x) / minimapRect.width),
                            Mathf.Clamp01(1f - (e.mousePosition.y - minimapRect.y) / minimapRect.height));
                        FocusUV(miniUV, Zoom);
                        e.Use();
                        hostWindow?.Repaint();
                    }
                }
            }

            if (e.type == EventType.MouseUp)
            {
                isMinimapDragging = false;
                if (isPanning)
                    isPanning = false;
            }

            // 9. 键盘快捷键 (F:定位我, G:聚焦视线◎, R/0:复位1x, [/]:调画笔大小)
            if (e.type == EventType.KeyDown && GUIUtility.keyboardControl == 0)
            {
                if (e.keyCode == KeyCode.F || e.keyCode == KeyCode.Home)
                {
                    FocusUV(camUV, Mathf.Max(Zoom, 3.6f));
                    e.Use();
                    hostWindow?.Repaint();
                }
                else if (e.keyCode == KeyCode.G)
                {
                    FocusUV(hitUV, Mathf.Max(Zoom, 4.0f));
                    e.Use();
                    hostWindow?.Repaint();
                }
                else if (e.keyCode == KeyCode.R || e.keyCode == KeyCode.Alpha0 || e.keyCode == KeyCode.Keypad0)
                {
                    ResetFullDomeView();
                    e.Use();
                    hostWindow?.Repaint();
                }
                else if (e.keyCode == KeyCode.LeftBracket)
                {
                    BrushRadius = Mathf.Clamp(BrushRadius * 0.84f, 0.008f, 0.32f);
                    e.Use();
                    hostWindow?.Repaint();
                }
                else if (e.keyCode == KeyCode.RightBracket)
                {
                    BrushRadius = Mathf.Clamp(BrushRadius * 1.18f, 0.008f, 0.32f);
                    e.Use();
                    hostWindow?.Repaint();
                }
            }

            // 10. 鼠标滚轮缩放 / Shift+滚轮调笔刷 / 右键中键拖拽平移 / 左键实时绘制
            if (mouseInMap && e.type == EventType.ScrollWheel)
            {
                if (e.shift)
                {
                    float factor = e.delta.y < 0f ? 1.12f : 0.89f;
                    BrushRadius = Mathf.Clamp(BrushRadius * factor, 0.008f, 0.32f);
                }
                else
                {
                    Vector2 norm = new Vector2(
                        Mathf.Clamp01((e.mousePosition.x - mapRect.xMin) / mapRect.width),
                        Mathf.Clamp01(1f - (e.mousePosition.y - mapRect.yMin) / mapRect.height));
                    float zoomFactor = e.delta.y < 0f ? 1.22f : (1f / 1.22f);
                    ZoomAtNormalizedPoint(norm, Zoom * zoomFactor);
                }
                e.Use();
                hostWindow?.Repaint();
            }
            else if (mouseInMap && e.type == EventType.MouseMove)
            {
                hostWindow?.Repaint();
            }
            else if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && !overHudButtons && !overMinimap && !isMinimapDragging)
            {
                bool panButton = e.button == 1 || e.button == 2 || (e.button == 0 && (e.alt || e.control));
                if (panButton && (mouseInMap || isPanning))
                {
                    if (e.type == EventType.MouseDown)
                        isPanning = true;
                    if (e.type == EventType.MouseDrag && isPanning)
                    {
                        PanMinUV.x -= (e.delta.x / mapRect.width) * viewSpanUV;
                        PanMinUV.y += (e.delta.y / mapRect.height) * viewSpanUV;
                        ClampPan();
                        hostWindow?.Repaint();
                    }
                    e.Use();
                }
                else if (e.button == 0 && mouseInMap)
                {
                    if (e.type == EventType.MouseDown)
                    {
                        Undo.RegisterCompleteObjectUndo(paintTex, "Paint CloudSkyLite Sky Map");
                        Undo.RecordObject(targetMaterial, "Enable CloudSkyLite Paint");
                        strokeCounter++;
                    }
                    Vector2 norm = new Vector2(
                        Mathf.Clamp01((e.mousePosition.x - mapRect.xMin) / mapRect.width),
                        Mathf.Clamp01(1f - (e.mousePosition.y - mapRect.yMin) / mapRect.height));
                    Vector2 paintUV = PanMinUV + norm * viewSpanUV;
                    float str = e.type == EventType.MouseDrag ? BrushStrength * 0.34f : BrushStrength;
                    float seed = strokeCounter * 2.17f + paintUV.x * 19.3f + paintUV.y * 41.7f;

                    RectInt dirty = CloudSkyLiteBaker.StampCloudPaintRadialBrush(
                        paintTex, paintUV, BrushRadius, str, activeBrushTargetCol, OrganicCloudBrush, seed);
                    CloudSkyLiteBaker.SyncTacticalMapDisplayTexture(paintTex, ref displayTex, NaturalRadarView, dirty);
                    CloudSkyLiteBaker.NotifyCloudPaintChanged(paintTex, dirty);

                    if (targetMaterial.GetFloat("_UseCloudPaint") < 0.5f)
                    {
                        targetMaterial.SetFloat("_UseCloudPaint", 1f);
                        CloudSkyLiteBaker.SyncKeywords(targetMaterial);
                        EditorUtility.SetDirty(targetMaterial);
                    }
                    onPresetDetached?.Invoke();
                    e.Use();
                    SceneView.RepaintAll();
                    hostWindow?.Repaint();
                }
            }
            else if (e.type == EventType.MouseUp && e.button == 0)
            {
                CloudSkyLiteBaker.SaveCloudPaintTextureToDisk(paintTex);
            }
        }

        private static void FillOrganicFullSkyCumulus(Texture2D tex)
        {
            if (tex == null)
                return;
            int w = tex.width;
            int h = tex.height;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; ++y)
            {
                float ny = y / (float)(h - 1) * 4.5f;
                for (int x = 0; x < w; ++x)
                {
                    float nx = x / (float)(w - 1) * 4.5f;
                    // Multi-scale organic cloud street density variation (0.68 .. 1.0) so full-sky fill looks natural!
                    float n = Mathf.PerlinNoise(nx + 3.1f, ny + 7.4f) * 0.65f
                            + Mathf.PerlinNoise(nx * 2.3f + 11.2f, ny * 2.3f - 4.8f) * 0.35f;
                    byte gVal = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(175f, 255f, n)), 0, 255);
                    pixels[y * w + x] = new Color32(0, gVal, 0, 255);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
        }

        public static void EnsureReasonablePaintDefaults(Material mat)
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

        private static Vector3 UVToMapLocalPx(Vector2 uv, Vector2 panMin, float viewSpan, float w, float h)
        {
            return new Vector3(
                ((uv.x - panMin.x) / viewSpan) * w,
                (1f - (uv.y - panMin.y) / viewSpan) * h,
                0f);
        }

        private static float PaintRadiusZoomedPx(Vector2 centerXZ, float radiusMeters, float spanM, bool domeMode, float viewSpanUV, float mapWidth)
        {
            Vector2 uv = CloudSkyLiteBaker.WorldXZToPaintUV(centerXZ + new Vector2(radiusMeters, 0f), centerXZ, spanM, domeMode);
            return (Mathf.Abs(uv.x - 0.5f) / viewSpanUV) * mapWidth;
        }

        private void DrawDynamicScaleBar(float w, float h, Vector2 centerXZ, float spanM, bool domeMode, float viewSpanUV)
        {
            Vector2 centerViewUV = PanMinUV + new Vector2(viewSpanUV * 0.5f, viewSpanUV * 0.5f);
            Vector2 sampleRightUV = centerViewUV + new Vector2(viewSpanUV * 0.22f, 0f);
            Vector2 p0 = CloudSkyLiteBaker.PaintUVToWorldXZ(centerViewUV, centerXZ, spanM, domeMode);
            Vector2 p1 = CloudSkyLiteBaker.PaintUVToWorldXZ(sampleRightUV, centerXZ, spanM, domeMode);
            float rawMeters = Mathf.Max(Vector2.Distance(p0, p1), 10f);

            float[] niceSteps = { 50f, 100f, 200f, 500f, 1000f, 2000f, 5000f, 10000f, 20000f };
            float chosenM = niceSteps[0];
            for (int i = 0; i < niceSteps.Length; ++i)
            {
                if (niceSteps[i] <= rawMeters * 1.35f)
                    chosenM = niceSteps[i];
            }

            float barPx = Mathf.Clamp((chosenM / rawMeters) * (w * 0.22f), 36f, 130f);
            float bx = 10f;
            float by = h - 24f;
            EditorGUI.DrawRect(new Rect(bx - 4f, by - 4f, barPx + 8f, 18f), new Color(0.05f, 0.08f, 0.13f, 0.78f));
            EditorGUI.DrawRect(new Rect(bx, by + 9f, barPx, 2f), new Color(0.78f, 0.92f, 1f, 0.92f));
            EditorGUI.DrawRect(new Rect(bx, by + 5f, 2f, 6f), new Color(0.78f, 0.92f, 1f, 0.92f));
            EditorGUI.DrawRect(new Rect(bx + barPx - 2f, by + 5f, 2f, 6f), new Color(0.78f, 0.92f, 1f, 0.92f));

            string label = chosenM >= 1000f ? $"{(chosenM * 0.001f):0.#} km" : $"{chosenM:0} m";
            DrawShadowedMiniLabel(new Rect(bx + 4f, by - 4f, barPx, 14f), label, new Color(0.85f, 0.95f, 1f, 0.95f));
        }

        private static void DrawRectOutline(Rect r, Color col, float thickness)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, thickness), col);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - thickness, r.width, thickness), col);
            EditorGUI.DrawRect(new Rect(r.x, r.y, thickness, r.height), col);
            EditorGUI.DrawRect(new Rect(r.xMax - thickness, r.y, thickness, r.height), col);
        }

        private static Camera GetActiveObserverCamera()
        {
            if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
                return SceneView.lastActiveSceneView.camera;
            return Camera.main;
        }

        private static Color GetPaintBrushColor(int mode)
        {
            if (mode == 1) return new Color(1f, 0f, 0f, 1f);
            if (mode == 2) return new Color(0f, 1f, 0f, 1f);
            if (mode == 3) return new Color(0f, 0f, 1f, 1f);
            return Color.black;
        }

        private static Color GetPaintBrushPreviewOutlineColor(int mode)
        {
            if (mode == 1) return new Color(1f, 0.38f, 0.38f, 0.95f);
            if (mode == 2) return new Color(0.55f, 1f, 0.65f, 0.95f);
            if (mode == 3) return new Color(0.48f, 0.75f, 1f, 0.95f);
            return new Color(1f, 1f, 1f, 0.92f);
        }

        private static string FormatCompassHeading(float yawDeg)
        {
            int idx = Mathf.RoundToInt(Mathf.Repeat(yawDeg, 360f) / 45f) % 8;
            string[] zh = { "北", "东北", "东", "东南", "南", "西南", "西", "西北" };
            string[] ja = { "北", "北東", "東", "南東", "南", "南西", "西", "北西" };
            string[] en = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            return CloudSkyLiteLoc.Tr(zh[idx], ja[idx], en[idx]);
        }

        private static GUIStyle s_shadowMiniStyle;
        private static GUIStyle s_fgMiniStyle;

        private static void DrawShadowedMiniLabel(Rect r, string text, Color fg)
        {
            if (s_shadowMiniStyle == null)
            {
                s_shadowMiniStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    normal = { textColor = new Color(0f, 0f, 0f, 0.92f) }
                };
            }
            if (s_fgMiniStyle == null)
                s_fgMiniStyle = new GUIStyle(EditorStyles.miniBoldLabel);

            s_fgMiniStyle.normal.textColor = fg;
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, s_shadowMiniStyle);
            GUI.Label(r, text, s_fgMiniStyle);
        }
    }

    /// <summary>
    /// 独立大窗口「天穹战术云图」(快捷键 Alt+M 随时开关，或在 Studio 内按 M 键弹出，大窗内再按 M 键关闭，如同游戏大地图！)
    /// </summary>
    public sealed class CloudSkyLiteMapWindow : EditorWindow
    {
        [SerializeField] private Material targetMaterial;
        [SerializeField] private CloudSkyLiteMapController mapController = new CloudSkyLiteMapController();
        [SerializeField] private Vector2 scrollPos;

        private Vector3 lastCamPos;
        private Quaternion lastCamRot = Quaternion.identity;

        [MenuItem("Tools/CloudSkyLite/Sky Tactical Map (Alt+M) &m", priority = -20)]
        public static void ToggleMapWindowMenu()
        {
            if (HasOpenInstances<CloudSkyLiteMapWindow>())
            {
                var existing = GetWindow<CloudSkyLiteMapWindow>(false, null, false);
                if (existing != null && focusedWindow == existing)
                {
                    existing.Close();
                    return;
                }
            }
            OpenOrFocus(null);
        }

        public static void OpenOrFocus(Material mat)
        {
            var win = GetWindow<CloudSkyLiteMapWindow>(false, "Sky Map (M)", true);
            win.titleContent = new GUIContent(CloudSkyLiteLoc.Tr("🗺 天穹云图 (M)", "🗺 スカイマップ (M)", "🗺 Sky Map (M)"));
            win.minSize = new Vector2(520f, 640f);
            if (win.position.width < 680f || win.position.height < 720f)
                win.position = new Rect(win.position.x, win.position.y, 780f, 840f);
            if (mat != null)
                win.targetMaterial = mat;
            else
                win.TryBindSceneMaterial();
            win.mapController.MarkDisplayDirty();
            win.Show();
            win.Focus();
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            SceneView.duringSceneGui += OnSceneViewGui;
            Undo.undoRedoPerformed += OnUndoRedo;
            CloudSkyLiteBaker.OnCloudPaintChanged += OnExternalPaintChanged;
            TryBindSceneMaterial();
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneViewGui;
            Undo.undoRedoPerformed -= OnUndoRedo;
            CloudSkyLiteBaker.OnCloudPaintChanged -= OnExternalPaintChanged;
            mapController?.Dispose();
        }

        private void OnExternalPaintChanged(Texture2D changedTex, RectInt? dirty)
        {
            if (targetMaterial == null || changedTex == null)
                return;
            if (targetMaterial.HasProperty("_Cloud25DPaintTex") && targetMaterial.GetTexture("_Cloud25DPaintTex") == changedTex)
            {
                mapController?.MarkDisplayDirty();
                Repaint();
            }
        }

        private void OnUndoRedo()
        {
            mapController?.MarkDisplayDirty();
            Repaint();
        }

        private void OnSceneViewGui(SceneView sv)
        {
            if (sv == null || sv.camera == null)
                return;
            Transform ct = sv.camera.transform;
            if ((ct.position - lastCamPos).sqrMagnitude > 0.04f
                || Quaternion.Angle(ct.rotation, lastCamRot) > 0.12f)
            {
                lastCamPos = ct.position;
                lastCamRot = ct.rotation;
                Repaint();
            }
        }

        private void TryBindSceneMaterial()
        {
            if (targetMaterial != null && targetMaterial.shader != null
                && targetMaterial.shader.name == CloudSkyLiteBaker.MainShaderName)
                return;

            Material sky = RenderSettings.skybox;
            if (sky != null && sky.shader != null && sky.shader.name == CloudSkyLiteBaker.MainShaderName)
            {
                targetMaterial = sky;
                return;
            }
            targetMaterial = AssetDatabase.LoadAssetAtPath<Material>(CloudSkyLiteBaker.Root + "/Presets/02_FairCumulus.mat");
        }

        private void OnGUI()
        {
            Event e = Event.current;
            // 像游戏里一样：在地图窗口按 M 或 Esc 直接收起地图！
            if (e.type == EventType.KeyDown && GUIUtility.keyboardControl == 0
                && (e.keyCode == KeyCode.M || e.keyCode == KeyCode.Escape))
            {
                e.Use();
                Close();
                return;
            }

            CloudSkyLiteGuiStyle.DrawCanvasBackground(new Rect(0f, 0f, position.width, position.height));

            TryBindSceneMaterial();
            CloudSkyLiteGuiStyle.DrawBrandHeader(
                CloudSkyLiteLoc.Tr("可缩放天穹手绘战术云图 · 滚轮缩放(1x~16x) · 右键拖图 · 按 M 关闭",
                    "ズーム対応・手描きスカイマップ · ホイールで拡大縮小 · Mキーで閉じる",
                    "Zoomable Tactical Cloud Map · Wheel to Zoom (1x..16x) · RMB to Pan · Press M to Close"),
                $"{mapController.Zoom:F1}x",
                CloudSkyLiteGuiStyle.AccentGold,
                "512×512 HD");

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                EditorGUI.BeginChangeCheck();
                targetMaterial = (Material)EditorGUILayout.ObjectField(
                    CloudSkyLiteLoc.Tr("当前天空材质", "対象スカイマテリアル", "Target Sky Material"),
                    targetMaterial, typeof(Material), false);
                if (EditorGUI.EndChangeCheck())
                    mapController.MarkDisplayDirty();

                if (CloudSkyLiteGuiStyle.DrawSecondaryButton(
                    CloudSkyLiteLoc.Content("返回 Studio 主面板", "Studioを開く", "Open Studio"), 20f))
                {
                    CloudSkyLiteStudioWindow.OpenWindow();
                }
                GUILayout.Space(8f);
            }

            if (targetMaterial == null || targetMaterial.shader == null
                || targetMaterial.shader.name != CloudSkyLiteBaker.MainShaderName)
            {
                EditorGUILayout.HelpBox(
                    CloudSkyLiteLoc.Tr("请先绑定使用 CloudSkyLite/BIRP/Physical 2.5D Sky 着色器的天空盒材质。",
                        "CloudSkyLite シェーダーのマテリアルを選択してください。",
                        "Please select a Material using CloudSkyLite/BIRP/Physical 2.5D Sky."),
                    MessageType.Info);
                return;
            }

            // 计算让地图自动撑满整个大窗口剩余高度的尺寸！
            float dynamicMapHeight = Mathf.Clamp(position.height - 320f, 340f, 1400f);

            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            GUILayout.Space(2f);
            CloudSkyLiteGuiStyle.BeginCard(
                CloudSkyLiteLoc.Tr("天穹战术云图交互台", "スカイマップ操作パネル", "Tactical Sky Map Deck"),
                CloudSkyLiteGuiStyle.AccentGold,
                CloudSkyLiteLoc.Tr("滚轮缩放 · 右键平移 · Shift+滚轮调笔刷", "ホイール:ズーム · 右ドラッグ:移動", "Wheel:Zoom · RMB:Pan"));

            mapController.DrawControlsAndMap(targetMaterial, this, dynamicMapHeight, showPopoutButton: false);

            CloudSkyLiteGuiStyle.EndCard();
            GUILayout.Space(6f);
            EditorGUILayout.EndScrollView();
        }
    }
}
