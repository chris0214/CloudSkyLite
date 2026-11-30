using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CloudSkyLite.Editor
{
    public enum CloudSkyLiteLanguage
    {
        ZhCN = 0,
        JaJP = 1,
        EnUS = 2
    }

    internal static class CloudSkyLiteLoc
    {
        private const string PrefKey = "CloudSkyLite.Studio.Language";
        private static int s_cachedLang = -1;

        public static CloudSkyLiteLanguage Language
        {
            get
            {
                if (s_cachedLang < 0)
                    s_cachedLang = Mathf.Clamp(EditorPrefs.GetInt(PrefKey, 0), 0, 2);
                return (CloudSkyLiteLanguage)s_cachedLang;
            }
            set
            {
                int next = Mathf.Clamp((int)value, 0, 2);
                if (s_cachedLang == next)
                    return;
                s_cachedLang = next;
                EditorPrefs.SetInt(PrefKey, next);
            }
        }

        public static readonly string[] LanguageShortLabels = { "中", "日", "EN" };

        public static string Tr(string zh, string ja, string en)
        {
            switch (Language)
            {
                case CloudSkyLiteLanguage.JaJP:
                    return string.IsNullOrEmpty(ja) ? zh : ja;
                case CloudSkyLiteLanguage.EnUS:
                    return string.IsNullOrEmpty(en) ? zh : en;
                default:
                    return zh;
            }
        }

        public static GUIContent Content(string zh, string ja, string en,
            string tipZh = null, string tipJa = null, string tipEn = null)
        {
            string label = Tr(zh, ja, en);
            string tip = tipZh == null ? string.Empty : Tr(tipZh, tipJa, tipEn);
            return string.IsNullOrEmpty(tip) ? new GUIContent(label) : new GUIContent(label, tip);
        }

        public static string CorePresetTitle(int index)
        {
            switch (index)
            {
                case 0: return Tr("晴朗蓝天", "快晴", "Clear Sky");
                case 1: return Tr("晴空积云", "晴天積雲", "Cumulus");
                case 2: return Tr("绯红晚霞", "夕焼け", "Afterglow");
                case 3: return Tr("清澈蓝调", "ブルーアワー", "Blue Hour");
                case 4: return Tr("极光星夜", "オーロラ星夜", "Aurora Night");
                case 5: return Tr("雨后双虹", "雨上がり二重虹", "Double Rainbow");
                default: return Tr("自定义", "カスタム", "Custom");
            }
        }

        public static string CorePresetSubtitle(int index)
        {
            switch (index)
            {
                case 0: return Tr("纯净 4 波段光谱晴空", "澄んだスペクトル青空", "Pure 4-band spectral sky");
                case 1: return Tr("自然连绵 2.5D 积云海", "立体的な積雲の海", "Natural 2.5D cumulus sea");
                case 2: return Tr("落日余晖绯红火烧云", "茜色の残照と巻雲", "Crimson sunset fire-clouds");
                case 3: return Tr("皇家钴蓝暮色与暖金带", "群青の薄明と残照", "Royal sapphire twilight");
                case 4: return Tr("绿紫极光幕帘与银河", "オーロラのカーテンと星夜", "Northern lights & stars");
                case 5: return Tr("跨云物理主副双彩虹", "雲を跨ぐ主虹と副虹", "41° & 52° double rainbow");
                default: return string.Empty;
            }
        }

        public static string[] FilterTabLabels() => new[]
        {
            Tr("全部", "すべて", "All"),
            Tr("云层与手绘", "雲層・手描き", "Clouds & Paint"),
            Tr("大气与日夜", "大気・昼夜", "Atmosphere"),
            Tr("星夜与极光", "星夜・オーロラ", "Night & Aurora"),
            Tr("彩虹光学", "虹・光学", "Rainbow"),
            Tr("烘焙与发布", "公開・工房", "Publish & Lab")
        };

        public static string[] ModePillLabels() => new[]
        {
            Tr("常用", "基本", "Basic"),
            Tr("专家", "詳細", "Expert")
        };

        public static string[] SunControlLabels() => new[]
        {
            Tr("手动太阳方向向量", "手動太陽ベクトル", "Manual Sun Vector"),
            Tr("跟随场景主方向光 (推荐 VRChat)", "シーン太陽ライト追従 (VRChat推奨)", "Follow Scene Sun Light (VRChat)"),
            Tr("材质内置 24h 自动时钟", "マテリアル内蔵 24h 時計", "Built-In 24h Auto Clock")
        };

        public static string[] HighCloudStyleLabels() => new[]
        {
            Tr("钩卷云丝 (Cirrus)", "鉤状巻雲 (Cirrus)", "Cirrus Uncinus"),
            Tr("高积云絮 (Altocumulus)", "高積雲 (Altocumulus)", "Altocumulus Rafts"),
            Tr("卷云 + 高积云混合", "巻雲・高積雲ブレンド", "Cirrus + Altocumulus")
        };

        public static string[] PublishSubTabLabels() => new[]
        {
            Tr("VRChat 零脚本发布", "VRChat ゼロスクリプト公開", "VRChat 0-Script Publish"),
            Tr("2.5D 贴图烘焙工坊", "2.5D テクスチャ工房", "2.5D Texture Baker"),
            Tr("俯视手绘云图画板", "手描き雲マップ", "Cloud Painter")
        };

        public static string[] PaintBrushLabels() => new[]
        {
            Tr("橡皮擦 · 恢复自动", "消しゴム・自動へ戻す", "Erase (Auto)"),
            Tr("R · 挖晴空无云窗", "R · 晴天の穴", "R · Clear Hole"),
            Tr("G · 种晴朗积云团", "G · 積雲を配置", "G · Cumulus"),
            Tr("B · 堆局部浓厚云", "B · 厚い雲層", "B · Dense Bank")
        };
    }

    /// <summary>
    /// CloudSkyLite Studio 圆角深色极简设计系统（与 CloudSky Studio 视觉语言 1:1 统一，兼容 Unity Dark / Light 皮肤）：
    /// 8px 硬件抗锯齿圆角卡片、1px 微边框、胶囊导航、6 张定制程序化缩略图、重置按钮与 24h 日月轨迹交互图。
    /// </summary>
    internal static class CloudSkyLiteGuiStyle
    {
        public static readonly Color AccentPrimary = new Color(0.231f, 0.510f, 0.965f, 1f); // #3B82F6 工作室主蓝
        public static readonly Color AccentSky     = new Color(0.275f, 0.580f, 0.945f, 1f); // 晴空蓝
        public static readonly Color AccentGold    = new Color(0.945f, 0.655f, 0.235f, 1f); // 晨昏暖金
        public static readonly Color AccentStorm   = new Color(0.545f, 0.460f, 0.925f, 1f); // 极光/彩虹靛紫
        public static readonly Color AccentNight   = new Color(0.380f, 0.545f, 0.945f, 1f); // 星夜蓝
        public static readonly Color AccentEmerald = new Color(0.145f, 0.635f, 0.435f, 1f); // 就绪翠绿
        public static readonly Color AccentTeal    = new Color(0.180f, 0.680f, 0.660f, 1f); // 工坊青绿
        public static readonly Color AccentWarn    = new Color(0.920f, 0.540f, 0.220f, 1f); // 提醒琥珀

        private static bool IsDark => EditorGUIUtility.isProSkin;

        public static Color CanvasBg     => IsDark ? new Color(0.110f, 0.118f, 0.133f, 1f) : new Color(0.910f, 0.922f, 0.941f, 1f);
        public static Color BannerBg     => IsDark ? new Color(0.125f, 0.135f, 0.155f, 1f) : new Color(0.875f, 0.892f, 0.920f, 1f);
        public static Color BannerBorder => IsDark ? new Color(0.205f, 0.225f, 0.260f, 1f) : new Color(0.740f, 0.768f, 0.812f, 1f);
        public static Color CardBg       => IsDark ? new Color(0.145f, 0.157f, 0.180f, 1f) : new Color(0.965f, 0.972f, 0.982f, 1f);
        public static Color CardSubBg    => IsDark ? new Color(0.118f, 0.129f, 0.151f, 1f) : new Color(0.890f, 0.904f, 0.926f, 1f);
        public static Color CardBorder   => IsDark ? new Color(0.212f, 0.231f, 0.267f, 1f) : new Color(0.780f, 0.804f, 0.840f, 1f);
        public static Color TextPrimary  => IsDark ? new Color(0.925f, 0.941f, 0.965f, 1f) : new Color(0.110f, 0.135f, 0.180f, 1f);
        public static Color TextMuted    => IsDark ? new Color(0.585f, 0.635f, 0.705f, 1f) : new Color(0.360f, 0.405f, 0.475f, 1f);
        public static Color TabActiveBg  => IsDark ? new Color(0.196f, 0.435f, 0.835f, 1f) : new Color(0.231f, 0.510f, 0.965f, 1f);
        public static Color ChipBg       => IsDark ? new Color(0.188f, 0.206f, 0.238f, 1f) : new Color(0.855f, 0.878f, 0.914f, 1f);
        public static Color ChipHoverBg  => IsDark ? new Color(0.235f, 0.258f, 0.298f, 1f) : new Color(0.805f, 0.838f, 0.890f, 1f);

        private static readonly Texture2D[] PresetThumbCache = new Texture2D[6];

        private static GUIStyle s_bannerTitle;
        private static GUIStyle s_bannerSub;
        private static GUIStyle s_badgeLabel;
        private static GUIStyle s_cardTitle;
        private static GUIStyle s_subHeader;
        private static GUIStyle s_mutedMini;
        private static GUIStyle s_pillLabel;
        private static GUIStyle s_pillLabelActive;
        private static GUIStyle s_presetCardTitle;
        private static GUIStyle s_presetCardSub;
        private static GUIStyle s_primaryBtnLabel;
        private static GUIStyle s_secondaryBtnLabel;
        private static GUIStyle s_searchFieldStyle;
        private static GUIStyle s_searchPlaceholder;
        private static GUIStyle s_telemetryText;
        private static GUIStyle s_cloudIconStyle;
        private static GUIStyle s_resetIconStyle;
        private static bool s_cachedSkin;

        private static void EnsureStyles()
        {
            if (s_bannerTitle != null && s_pillLabel != null && s_cachedSkin == IsDark)
                return;
            s_cachedSkin = IsDark;

            s_bannerTitle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                normal = { textColor = TextPrimary }
            };

            s_bannerSub = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 10,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                normal = { textColor = TextMuted }
            };

            s_badgeLabel = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(7, 7, 2, 2),
                margin = new RectOffset(0, 0, 0, 0),
                normal = { textColor = Color.white }
            };

            s_cardTitle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(2, 2, 1, 1),
                margin = new RectOffset(0, 0, 0, 0),
                normal = { textColor = TextPrimary }
            };

            s_subHeader = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 11,
                richText = true,
                padding = new RectOffset(0, 0, 4, 2),
                normal = { textColor = IsDark ? new Color(0.74f, 0.84f, 0.96f, 1f) : new Color(0.16f, 0.36f, 0.62f, 1f) }
            };

            s_mutedMini = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 10,
                wordWrap = true,
                richText = true,
                normal = { textColor = TextMuted }
            };

            s_pillLabel = new GUIStyle(EditorStyles.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(6, 6, 2, 2),
                normal = { textColor = TextMuted }
            };

            s_pillLabelActive = new GUIStyle(s_pillLabel)
            {
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            s_presetCardTitle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
                normal = { textColor = TextPrimary }
            };

            s_presetCardSub = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 9,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
                normal = { textColor = TextMuted }
            };

            s_primaryBtnLabel = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 2, 2),
                normal = { textColor = Color.white }
            };

            s_secondaryBtnLabel = new GUIStyle(EditorStyles.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(6, 6, 2, 2),
                normal = { textColor = TextPrimary }
            };

            s_searchFieldStyle = new GUIStyle(EditorStyles.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(22, 18, 2, 2),
                normal = { textColor = TextPrimary },
                focused = { textColor = TextPrimary }
            };

            s_searchPlaceholder = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(22, 6, 2, 2),
                normal = { textColor = TextMuted }
            };

            s_telemetryText = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 10,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = TextMuted }
            };

            s_cloudIconStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                normal = { textColor = Color.white }
            };

            s_resetIconStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 11,
                normal = { textColor = TextMuted }
            };
        }

        public static void DrawRoundedRect(Rect rect, Color fill, float radius = 8f)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f)
                return;
            float r = Mathf.Min(radius, Mathf.Min(rect.width, rect.height) * 0.5f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                fill, Vector4.zero, new Vector4(r, r, r, r));
        }

        public static void DrawRoundedBorder(Rect rect, Color border, float radius = 8f, float borderWidth = 1f)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f)
                return;
            float r = Mathf.Min(radius, Mathf.Min(rect.width, rect.height) * 0.5f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                border, new Vector4(borderWidth, borderWidth, borderWidth, borderWidth), new Vector4(r, r, r, r));
        }

        public static void DrawRoundedBox(Rect rect, Color fill, Color border, float radius = 8f, float borderWidth = 1f)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f)
                return;
            DrawRoundedRect(rect, fill, radius);
            if (border.a > 0.001f && borderWidth > 0f)
                DrawRoundedBorder(rect, border, radius, borderWidth);
        }

        public static void DrawCanvasBackground(Rect windowRect)
        {
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(windowRect, CanvasBg);
        }

        public static void DrawStudioTopBar(
            string title,
            bool liveActive,
            string statusText,
            Color statusColor,
            Action onClickStatus,
            ref string searchQuery,
            bool showSearch = true)
        {
            EnsureStyles();
            Rect bar = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, BannerBg);
                EditorGUI.DrawRect(new Rect(bar.x, bar.yMax - 1f, bar.width, 1f), BannerBorder);
            }

            GUILayout.Space(7f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10f);

                Rect iconRect = GUILayoutUtility.GetRect(24f, 24f, GUILayout.Width(24f), GUILayout.Height(24f));
                if (Event.current.type == EventType.Repaint)
                {
                    DrawRoundedRect(iconRect, AccentPrimary, 6f);
                    GUI.Label(iconRect, "☁", s_cloudIconStyle);
                }

                GUILayout.Space(7f);
                GUILayout.Label(title, s_bannerTitle, GUILayout.Height(24f), GUILayout.ExpandWidth(false));

                if (!string.IsNullOrEmpty(statusText))
                {
                    GUILayout.Space(8f);
                    Vector2 pillSize = s_badgeLabel.CalcSize(new GUIContent(statusText));
                    Rect pillRect = GUILayoutUtility.GetRect(pillSize.x + 12f, 20f,
                        GUILayout.Width(pillSize.x + 12f), GUILayout.Height(20f));
                    pillRect.y += 2f;
                    bool hover = pillRect.Contains(Event.current.mousePosition);
                    if (onClickStatus != null)
                        EditorGUIUtility.AddCursorRect(pillRect, MouseCursor.Link);
                    if (Event.current.type == EventType.Repaint)
                    {
                        Color bg = liveActive
                            ? new Color(statusColor.r, statusColor.g, statusColor.b, hover ? 0.95f : 0.82f)
                            : (hover ? ChipHoverBg : ChipBg);
                        DrawRoundedBox(pillRect, bg, liveActive ? Color.clear : CardBorder, 10f, 1f);
                        GUI.Label(pillRect, statusText, s_badgeLabel);
                    }
                    if (onClickStatus != null && Event.current.type == EventType.MouseDown
                        && Event.current.button == 0 && pillRect.Contains(Event.current.mousePosition))
                    {
                        onClickStatus.Invoke();
                        Event.current.Use();
                    }
                }

                GUILayout.FlexibleSpace();

                if (showSearch && EditorGUIUtility.currentViewWidth >= 500f)
                {
                    float searchW = Mathf.Clamp(EditorGUIUtility.currentViewWidth * 0.24f, 128f, 210f);
                    Rect sRect = GUILayoutUtility.GetRect(searchW, 22f, GUILayout.Width(searchW), GUILayout.Height(22f));
                    sRect.y += 1f;
                    DrawRoundedSearchBox(sRect, ref searchQuery);
                    GUILayout.Space(6f);
                }

                DrawLanguageSwitcher();
                GUILayout.Space(10f);
            }
            GUILayout.Space(7f);
            EditorGUILayout.EndVertical();
        }

        public static void DrawRoundedSearchBox(Rect rect, ref string query)
        {
            EnsureStyles();
            bool hasFocus = GUI.GetNameOfFocusedControl() == "CloudSkyLiteSearchField";
            if (Event.current.type == EventType.Repaint)
            {
                DrawRoundedBox(rect, CardSubBg, hasFocus ? AccentPrimary : CardBorder, 11f, 1f);
                Rect iconR = new Rect(rect.x + 6f, rect.y + 3f, 14f, 16f);
                Texture searchIcon = EditorGUIUtility.IconContent("Search Icon")?.image;
                if (searchIcon != null)
                    GUI.DrawTexture(iconR, searchIcon, ScaleMode.ScaleToFit, true, 0f, TextMuted, 0f, 0f);
            }

            Rect clearRect = new Rect(rect.xMax - 18f, rect.y + 2f, 16f, 18f);
            if (!string.IsNullOrEmpty(query))
            {
                EditorGUIUtility.AddCursorRect(clearRect, MouseCursor.Link);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && clearRect.Contains(Event.current.mousePosition))
                {
                    query = string.Empty;
                    GUI.FocusControl(null);
                    GUI.changed = true;
                    Event.current.Use();
                }
            }

            GUI.SetNextControlName("CloudSkyLiteSearchField");
            string next = GUI.TextField(rect, query ?? string.Empty, s_searchFieldStyle);
            if (next != (query ?? string.Empty))
                query = next;

            if (Event.current.type == EventType.Repaint)
            {
                if (string.IsNullOrEmpty(query) && !hasFocus)
                    GUI.Label(rect, CloudSkyLiteLoc.Tr("搜索参数...", "パラメータ検索...", "Search..."), s_searchPlaceholder);
                else if (!string.IsNullOrEmpty(query))
                    GUI.Label(clearRect, "×", s_resetIconStyle);
            }
        }

        public static void DrawLanguageSwitcher()
        {
            EnsureStyles();
            int cur = (int)CloudSkyLiteLoc.Language;
            Rect outer = GUILayoutUtility.GetRect(78f, 22f, GUILayout.Width(78f), GUILayout.Height(22f));
            outer.y += 1f;
            if (Event.current.type == EventType.Repaint)
                DrawRoundedBox(outer, CardSubBg, CardBorder, 11f, 1f);

            float cellW = (outer.width - 4f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                Rect cell = new Rect(outer.x + 2f + i * cellW, outer.y + 2f, cellW, outer.height - 4f);
                bool active = i == cur;
                EditorGUIUtility.AddCursorRect(cell, MouseCursor.Link);
                if (Event.current.type == EventType.Repaint)
                {
                    if (active)
                        DrawRoundedRect(cell, AccentPrimary, 9f);
                    GUI.Label(cell, CloudSkyLiteLoc.LanguageShortLabels[i], active ? s_pillLabelActive : s_pillLabel);
                }
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && cell.Contains(Event.current.mousePosition))
                {
                    CloudSkyLiteLoc.Language = (CloudSkyLiteLanguage)i;
                    GUI.changed = true;
                    Event.current.Use();
                }
            }
        }

        public static void DrawBrandHeader(string subtitle, string statusText, Color statusColor, string versionTag = "2.5D Lite")
        {
            EnsureStyles();
            Rect rect = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, BannerBg);
                EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), BannerBorder);
            }

            GUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(8f);
                Rect iconRect = GUILayoutUtility.GetRect(24f, 24f, GUILayout.Width(24f), GUILayout.Height(24f));
                if (Event.current.type == EventType.Repaint)
                {
                    DrawRoundedRect(iconRect, AccentPrimary, 6f);
                    GUI.Label(iconRect, "☁", s_cloudIconStyle);
                }

                GUILayout.Space(6f);
                using (new EditorGUILayout.VerticalScope())
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("CloudSkyLite", s_bannerTitle, GUILayout.ExpandWidth(false));
                        if (!string.IsNullOrEmpty(versionTag))
                        {
                            GUILayout.Space(5f);
                            DrawPill(versionTag, new Color(AccentPrimary.r, AccentPrimary.g, AccentPrimary.b, 0.85f));
                        }
                    }
                    if (!string.IsNullOrEmpty(subtitle))
                        GUILayout.Label(subtitle, s_bannerSub);
                }

                GUILayout.FlexibleSpace();
                if (!string.IsNullOrEmpty(statusText))
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Space(3f);
                        DrawPill(statusText, statusColor);
                    }
                    GUILayout.Space(6f);
                }
                DrawLanguageSwitcher();
                GUILayout.Space(8f);
            }
            GUILayout.Space(6f);
            EditorGUILayout.EndVertical();
            GUILayout.Space(4f);
        }

        public static void DrawPill(string text, Color bgColor)
        {
            EnsureStyles();
            GUIContent content = new GUIContent(text);
            Vector2 size = s_badgeLabel.CalcSize(content);
            Rect r = GUILayoutUtility.GetRect(size.x + 8f, 18f, GUILayout.Width(size.x + 8f), GUILayout.Height(18f));
            if (Event.current.type == EventType.Repaint)
            {
                DrawRoundedRect(r, bgColor, 9f);
                GUI.Label(r, content, s_badgeLabel);
            }
        }

        public static int DrawSegmentedPills(int current, string[] labels, float height = 26f, float fixedWidth = 0f)
        {
            EnsureStyles();
            int next = current;
            Rect outer = fixedWidth > 0f
                ? GUILayoutUtility.GetRect(fixedWidth, height, GUILayout.Width(fixedWidth), GUILayout.Height(height))
                : GUILayoutUtility.GetRect(100f, height, GUILayout.ExpandWidth(true), GUILayout.Height(height));

            if (Event.current.type == EventType.Repaint)
                DrawRoundedBox(outer, CardSubBg, CardBorder, 7f, 1f);

            int count = Mathf.Max(1, labels.Length);
            float innerW = Mathf.Max(1f, outer.width - 6f);
            float itemW = innerW / count;
            for (int i = 0; i < count; i++)
            {
                Rect cell = new Rect(outer.x + 3f + i * itemW, outer.y + 3f, itemW, outer.height - 6f);
                bool active = i == current;
                bool hover = cell.Contains(Event.current.mousePosition);
                EditorGUIUtility.AddCursorRect(cell, MouseCursor.Link);
                if (Event.current.type == EventType.Repaint)
                {
                    if (active)
                        DrawRoundedRect(cell, TabActiveBg, 5f);
                    else if (hover)
                        DrawRoundedRect(cell, ChipHoverBg, 5f);
                    GUI.Label(cell, labels[i], active ? s_pillLabelActive : s_pillLabel);
                }
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && cell.Contains(Event.current.mousePosition))
                {
                    next = i;
                    GUI.changed = true;
                    Event.current.Use();
                }
            }
            return next;
        }

        public static bool DrawPresetCard(Rect rect, int presetIndex, string title, string subtitle, bool selected)
        {
            EnsureStyles();
            bool hover = rect.Contains(Event.current.mousePosition);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);

            if (Event.current.type == EventType.Repaint)
            {
                Color bg = selected
                    ? (IsDark ? new Color(0.175f, 0.215f, 0.285f, 1f) : new Color(0.88f, 0.93f, 1.0f, 1f))
                    : (hover ? ChipHoverBg : CardBg);
                Color border = selected ? AccentPrimary : (hover ? new Color(0.32f, 0.36f, 0.43f, 1f) : CardBorder);
                DrawRoundedBox(rect, bg, border, 7f, selected ? 1.8f : 1f);

                float thumbH = Mathf.Clamp(rect.height - 22f, 22f, 44f);
                Rect thumbRect = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, thumbH);
                Texture2D thumb = GetPresetThumbnail(presetIndex);
                if (thumb != null)
                {
                    GUI.DrawTexture(thumbRect, thumb, ScaleMode.ScaleAndCrop, true, 0f,
                        Color.white, Vector4.zero, new Vector4(5f, 5f, 2f, 2f));
                }

                Rect labelRow = new Rect(rect.x + 6f, thumbRect.yMax + 2f, rect.width - 12f, 17f);
                if (selected)
                {
                    Rect dot = new Rect(labelRow.x, labelRow.y + 5f, 6f, 6f);
                    DrawRoundedRect(dot, AccentPrimary, 3f);
                    labelRow.x += 9f;
                    labelRow.width -= 9f;
                }
                GUI.Label(labelRow, new GUIContent(title, subtitle), s_presetCardTitle);
            }

            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && rect.Contains(Event.current.mousePosition))
            {
                GUI.changed = true;
                Event.current.Use();
                return true;
            }
            return false;
        }

        public static Texture2D GetPresetThumbnail(int index)
        {
            int idx = Mathf.Clamp(index, 0, 5);
            if (PresetThumbCache[idx] != null)
                return PresetThumbCache[idx];

            const int w = 96;
            const int h = 44;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    Color col = EvaluatePresetThumbPixel(idx, u, v);
                    if (v < 0.08f)
                        col = Color.Lerp(new Color(0.06f, 0.07f, 0.09f, 1f), col, v / 0.08f);
                    pixels[y * w + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            PresetThumbCache[idx] = tex;
            return tex;
        }

        private static Color EvaluatePresetThumbPixel(int idx, float u, float v)
        {
            float n1 = Mathf.PerlinNoise(u * 4.2f + idx * 3.1f, v * 3.6f + 1.7f);
            float n2 = Mathf.PerlinNoise(u * 9.5f + 5.2f, v * 7.8f + idx * 2.3f);
            float fbm = n1 * 0.68f + n2 * 0.32f;

            switch (idx)
            {
                case 0: // 晴朗蓝天
                {
                    Color sky = Color.Lerp(new Color(0.56f, 0.80f, 0.98f), new Color(0.14f, 0.42f, 0.82f), Mathf.Pow(v, 0.72f));
                    float sunDist = Vector2.Distance(new Vector2(u, v), new Vector2(0.76f, 0.66f));
                    float sunGlow = Mathf.Exp(-sunDist * 7.5f) * 0.42f + Mathf.SmoothStep(0.08f, 0.02f, sunDist) * 0.65f;
                    return sky + new Color(1.0f, 0.95f, 0.82f) * sunGlow;
                }
                case 1: // 晴空积云
                {
                    Color sky = Color.Lerp(new Color(0.54f, 0.78f, 0.97f), new Color(0.17f, 0.46f, 0.85f), Mathf.Pow(v, 0.75f));
                    float dome = Mathf.Sin(u * Mathf.PI) * 0.18f;
                    float heightMask = 1f - Mathf.Abs(v - (0.38f + dome * 0.5f)) * 2.5f;
                    float cloud = Mathf.SmoothStep(0.42f, 0.68f, fbm * 0.85f + heightMask * 0.48f);
                    Color cloudCol = Color.Lerp(new Color(0.56f, 0.68f, 0.84f), new Color(0.99f, 0.99f, 1.00f),
                        Mathf.Clamp01((v - 0.25f) * 2.4f + n2 * 0.25f));
                    return Color.Lerp(sky, cloudCol, cloud);
                }
                case 2: // 绯红晚霞
                {
                    Color zenith = new Color(0.11f, 0.18f, 0.38f);
                    Color mid = new Color(0.72f, 0.24f, 0.28f);
                    Color horiz = new Color(0.98f, 0.54f, 0.18f);
                    Color sky = v < 0.42f ? Color.Lerp(horiz, mid, v / 0.42f) : Color.Lerp(mid, zenith, (v - 0.42f) / 0.58f);
                    float sunGlow = Mathf.Exp(-Vector2.Distance(new Vector2(u, v), new Vector2(0.52f, 0.14f)) * 5.2f) * 0.45f;
                    sky += new Color(1.0f, 0.65f, 0.22f) * sunGlow;
                    float lowCloud = Mathf.SmoothStep(0.48f, 0.70f, fbm + (1f - Mathf.Abs(v - 0.28f) * 4.2f) * 0.35f);
                    Color lowCol = Color.Lerp(new Color(0.28f, 0.11f, 0.14f), new Color(0.94f, 0.40f, 0.20f), Mathf.Clamp01((0.34f - v) * 3.5f));
                    return Color.Lerp(sky, lowCol, lowCloud * 0.88f);
                }
                case 3: // 清澈蓝调
                {
                    Color amberRibbon = new Color(0.88f, 0.52f, 0.24f);
                    Color mid = new Color(0.14f, 0.36f, 0.76f);
                    Color zenith = new Color(0.06f, 0.16f, 0.44f);
                    Color sky = v < 0.16f
                        ? Color.Lerp(amberRibbon, mid, v / 0.16f)
                        : Color.Lerp(mid, zenith, (v - 0.16f) / 0.84f);
                    float cloud = Mathf.SmoothStep(0.50f, 0.72f, fbm + (1f - Mathf.Abs(v - 0.26f) * 4.2f) * 0.32f);
                    return Color.Lerp(sky, new Color(0.07f, 0.14f, 0.30f), cloud * 0.82f);
                }
                case 4: // 极光星夜
                {
                    Color sky = Color.Lerp(new Color(0.03f, 0.05f, 0.11f), new Color(0.01f, 0.02f, 0.06f), v);
                    float curtainY = 0.36f + Mathf.Sin(u * 5.5f + 0.4f) * 0.12f;
                    float dv = v - curtainY;
                    if (dv > -0.05f && dv < 0.52f)
                    {
                        float rays = 0.55f + 0.45f * Mathf.Sin(u * 46f + Mathf.Sin(u * 9f) * 2f);
                        float env = Mathf.SmoothStep(-0.05f, 0.06f, dv) * Mathf.Exp(-Mathf.Max(dv, 0f) * 4.5f);
                        Color aurCol = Color.Lerp(new Color(0.12f, 0.95f, 0.48f), new Color(0.62f, 0.18f, 0.55f), Mathf.Clamp01(dv * 2.2f));
                        sky += aurCol * (env * rays * 0.92f);
                    }
                    float lowCloud = Mathf.SmoothStep(0.54f, 0.76f, fbm + (1f - Mathf.Abs(v - 0.18f) * 5.5f) * 0.35f);
                    return Color.Lerp(sky, new Color(0.08f, 0.11f, 0.18f), lowCloud * 0.85f);
                }
                default: // 雨后双虹
                {
                    Color sky = Color.Lerp(new Color(0.54f, 0.76f, 0.95f), new Color(0.19f, 0.46f, 0.84f), Mathf.Pow(v, 0.75f));
                    Vector2 c = new Vector2(0.50f, -0.15f);
                    float r = Vector2.Distance(new Vector2(u * 1.35f - 0.175f, v), c);
                    float b1 = Mathf.Exp(-Mathf.Pow((r - 0.62f) / 0.045f, 2f));
                    float b2 = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.055f, 2f)) * 0.50f;
                    Color bow1 = Color.HSVToRGB(Mathf.Clamp01((0.66f - r) / 0.09f) * 0.78f, 0.85f, 1.0f);
                    Color bow2 = Color.HSVToRGB(Mathf.Clamp01((r - 0.73f) / 0.10f) * 0.78f, 0.80f, 1.0f);
                    float cloud = Mathf.SmoothStep(0.46f, 0.70f, fbm + (1f - Mathf.Abs(v - 0.32f) * 3.2f) * 0.38f);
                    Color comp = Color.Lerp(sky, new Color(0.96f, 0.97f, 0.99f), cloud * 0.85f);
                    return comp + bow1 * (b1 * 0.58f) + bow2 * (b2 * 0.48f);
                }
            }
        }

        public static void BeginCard(string title, Color accent, string rightHint = null)
        {
            EnsureStyles();
            GUILayout.Space(4f);
            Rect outer = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
                DrawRoundedBox(outer, CardBg, CardBorder, 8f, 1f);

            GUILayout.Space(7f);
            if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(rightHint))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(10f);
                    if (!string.IsNullOrEmpty(title))
                    {
                        Rect dotR = GUILayoutUtility.GetRect(6f, 18f, GUILayout.Width(6f), GUILayout.Height(18f));
                        if (Event.current.type == EventType.Repaint)
                            DrawRoundedRect(new Rect(dotR.x, dotR.y + 6f, 6f, 6f), accent, 3f);
                        GUILayout.Space(5f);
                        GUILayout.Label(title, s_cardTitle);
                    }
                    if (!string.IsNullOrEmpty(rightHint))
                    {
                        GUILayout.FlexibleSpace();
                        GUILayout.Label(rightHint, s_mutedMini, GUILayout.ExpandWidth(false));
                    }
                    GUILayout.Space(10f);
                }
                GUILayout.Space(3f);
                Rect line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(new Rect(line.x + 10f, line.y, Mathf.Max(0f, line.width - 20f), 1f),
                        new Color(CardBorder.r, CardBorder.g, CardBorder.b, 0.65f));
                }
                GUILayout.Space(5f);
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(10f);
            EditorGUILayout.BeginVertical();
        }

        public static void EndCard()
        {
            EditorGUILayout.EndVertical();
            GUILayout.Space(10f);
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(8f);
            EditorGUILayout.EndVertical();
        }

        public static bool BeginFoldoutCard(string title, Color accent, ref bool expanded, string rightHint = null)
        {
            EnsureStyles();
            GUILayout.Space(4f);
            Rect outer = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
                DrawRoundedBox(outer, CardBg, CardBorder, 8f, 1f);

            bool wasExpanded = expanded;
            Rect headerRect = GUILayoutUtility.GetRect(100f, 28f, GUILayout.ExpandWidth(true));
            EditorGUIUtility.AddCursorRect(headerRect, MouseCursor.Link);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && headerRect.Contains(Event.current.mousePosition))
            {
                expanded = !expanded;
                GUI.changed = true;
                Event.current.Use();
            }
            if (Event.current.type == EventType.Repaint)
            {
                Rect dotRect = new Rect(headerRect.x + 10f, headerRect.y + 11f, 6f, 6f);
                DrawRoundedRect(dotRect, new Color(accent.r, accent.g, accent.b, wasExpanded ? 0.95f : 0.55f), 3f);
                string arrow = wasExpanded ? "▾ " : "▸ ";
                GUI.Label(new Rect(headerRect.x + 20f, headerRect.y + 5f, headerRect.width - 32f, 18f),
                    arrow + title, s_cardTitle);
                if (!string.IsNullOrEmpty(rightHint))
                {
                    Vector2 hintSize = s_mutedMini.CalcSize(new GUIContent(rightHint));
                    Rect chipR = new Rect(headerRect.xMax - hintSize.x - 18f, headerRect.y + 5f, hintSize.x + 8f, 18f);
                    DrawRoundedRect(chipR, CardSubBg, 5f);
                    GUI.Label(new Rect(chipR.x + 4f, chipR.y + 1f, hintSize.x + 2f, 16f), rightHint, s_mutedMini);
                }
            }

            if (!wasExpanded)
            {
                EditorGUILayout.EndVertical();
                return false;
            }

            Rect line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(line.x + 10f, line.y, Mathf.Max(0f, line.width - 20f), 1f),
                    new Color(CardBorder.r, CardBorder.g, CardBorder.b, 0.65f));
            }
            GUILayout.Space(5f);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(10f);
            EditorGUILayout.BeginVertical();
            return true;
        }

        public static void EndFoldoutCard() => EndCard();

        public static void DrawSubHeader(string text)
        {
            EnsureStyles();
            GUILayout.Space(4f);
            GUILayout.Label(text, s_subHeader);
        }

        public static void DrawMutedNote(string text)
        {
            EnsureStyles();
            GUILayout.Label(text, s_mutedMini);
        }

        public static void DrawTelemetryStrip(string leftInfo, string rightInfo = null)
        {
            EnsureStyles();
            Rect rect = EditorGUILayout.BeginHorizontal();
            if (Event.current.type == EventType.Repaint)
                DrawRoundedBox(rect, CardSubBg, CardBorder, 6f, 1f);
            GUILayout.Space(8f);
            GUILayout.Label(leftInfo, s_telemetryText, GUILayout.Height(20f));
            if (!string.IsNullOrEmpty(rightInfo))
            {
                GUILayout.FlexibleSpace();
                GUILayout.Label(rightInfo, s_telemetryText, GUILayout.Height(20f));
            }
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(3f);
        }

        public static bool DrawAccentButton(string label, Color bgColor, float height = 28f, float width = 0f)
        {
            EnsureStyles();
            GUIContent content = new GUIContent(label);
            Rect r = width > 0f
                ? GUILayoutUtility.GetRect(content, s_primaryBtnLabel, GUILayout.Height(height), GUILayout.Width(width))
                : GUILayoutUtility.GetRect(content, s_primaryBtnLabel, GUILayout.Height(height), GUILayout.ExpandWidth(true));
            bool hover = r.Contains(Event.current.mousePosition);
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            if (Event.current.type == EventType.Repaint)
            {
                Color fill = GUI.enabled
                    ? (hover ? Color.Lerp(bgColor, Color.white, 0.12f) : bgColor)
                    : new Color(bgColor.r * 0.45f, bgColor.g * 0.45f, bgColor.b * 0.45f, 0.55f);
                DrawRoundedRect(r, fill, 6f);
                GUI.Label(r, content, height >= 28f ? s_primaryBtnLabel : s_badgeLabel);
            }
            if (GUI.enabled && Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
            {
                GUI.changed = true;
                Event.current.Use();
                return true;
            }
            return false;
        }

        public static bool DrawSecondaryButton(GUIContent content, float height = 22f, float width = 0f)
        {
            EnsureStyles();
            Rect r = width > 0f
                ? GUILayoutUtility.GetRect(content, s_secondaryBtnLabel, GUILayout.Height(height), GUILayout.Width(width))
                : GUILayoutUtility.GetRect(content, s_secondaryBtnLabel, GUILayout.Height(height));
            bool hover = r.Contains(Event.current.mousePosition);
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            if (Event.current.type == EventType.Repaint)
            {
                DrawRoundedBox(r, hover && GUI.enabled ? ChipHoverBg : ChipBg, CardBorder, 5f, 1f);
                GUI.Label(r, content, s_secondaryBtnLabel);
            }
            if (GUI.enabled && Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
            {
                GUI.changed = true;
                Event.current.Use();
                return true;
            }
            return false;
        }

        public static bool DrawResetButton(string tooltip = null)
        {
            EnsureStyles();
            string tip = tooltip ?? CloudSkyLiteLoc.Tr("恢复默认值", "初期値に戻す", "Reset to default");
            Rect r = GUILayoutUtility.GetRect(20f, 18f, GUILayout.Width(20f), GUILayout.Height(18f));
            bool hover = r.Contains(Event.current.mousePosition);
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            if (Event.current.type == EventType.Repaint)
            {
                if (hover)
                    DrawRoundedRect(r, ChipHoverBg, 4f);
                GUI.Label(r, new GUIContent("↺", tip), s_resetIconStyle);
            }
            if (GUI.enabled && Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
            {
                GUI.FocusControl(null);
                GUI.changed = true;
                Event.current.Use();
                return true;
            }
            return false;
        }

        // =====================================================================
        // 24h 日月仰角轨迹交互曲线图（支持直接鼠标横拖曲线预览日出/晚霞/蓝调/星夜！）
        // =====================================================================
        public static bool DrawCelestialElevationGraph(Material mat, float currentHours, out float nextHours)
        {
            EnsureStyles();
            nextHours = currentHours;
            if (mat == null)
                return false;

            Rect rect = GUILayoutUtility.GetRect(120f, 76f, GUILayout.ExpandWidth(true), GUILayout.Height(76f));
            Rect plot = new Rect(rect.x + 28f, rect.y + 8f, Mathf.Max(40f, rect.width - 36f), rect.height - 20f);

            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            Event ev = Event.current;
            bool scrubbed = false;
            EditorGUIUtility.AddCursorRect(plot, MouseCursor.SlideArrow);

            if ((ev.type == EventType.MouseDown && plot.Contains(ev.mousePosition) && ev.button == 0)
                || (ev.type == EventType.MouseDrag && GUIUtility.hotControl == controlId))
            {
                if (ev.type == EventType.MouseDown)
                    GUIUtility.hotControl = controlId;
                float t01 = Mathf.Clamp01((ev.mousePosition.x - plot.x) / Mathf.Max(1f, plot.width));
                nextHours = t01 * 24f;
                scrubbed = true;
                GUI.changed = true;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && GUIUtility.hotControl == controlId)
            {
                GUIUtility.hotControl = 0;
                ev.Use();
            }

            if (ev.type == EventType.Repaint)
            {
                DrawRoundedBox(rect, CardSubBg, CardBorder, 6f, 1f);

                float MapY(float elevDeg)
                {
                    float norm = Mathf.InverseLerp(-45f, 90f, Mathf.Clamp(elevDeg, -45f, 90f));
                    return Mathf.Lerp(plot.yMax, plot.y, norm);
                }

                float yZero = MapY(0f);
                float yBlue = MapY(-8f);
                EditorGUI.DrawRect(new Rect(plot.x, yZero, plot.width, Mathf.Max(1f, yBlue - yZero)),
                    new Color(0.18f, 0.42f, 0.88f, 0.22f));
                EditorGUI.DrawRect(new Rect(plot.x, yZero, plot.width, 1f),
                    new Color(0.55f, 0.62f, 0.72f, 0.35f));

                GUI.Label(new Rect(rect.x + 4f, MapY(65f) - 7f, 24f, 14f), "+65°", s_presetCardSub);
                GUI.Label(new Rect(rect.x + 6f, yZero - 7f, 22f, 14f), " 0°", s_presetCardSub);
                GUI.Label(new Rect(plot.x, rect.yMax - 13f, 34f, 12f), "00:00", s_presetCardSub);
                GUI.Label(new Rect(plot.center.x - 14f, rect.yMax - 13f, 34f, 12f), "12:00", s_presetCardSub);
                GUI.Label(new Rect(plot.xMax - 28f, rect.yMax - 13f, 32f, 12f), "24:00", s_presetCardSub);

                float tilt = mat.HasProperty("_SunLatitudeTilt") ? mat.GetFloat("_SunLatitudeTilt") : 28f;
                float az = mat.HasProperty("_SunAzimuthOffset") ? mat.GetFloat("_SunAzimuthOffset") : 0f;
                bool moonOn = mat.HasProperty("_MoonEnabled") && mat.GetFloat("_MoonEnabled") > 0.5f;
                bool autoOpp = !mat.HasProperty("_AutoOppositeMoon") || mat.GetFloat("_AutoOppositeMoon") > 0.5f;
                Vector3 manualMoon = mat.HasProperty("_MoonDirection") ? (Vector3)mat.GetVector("_MoonDirection") : Vector3.up;

                const int samples = 49;
                Vector3[] sunPts = new Vector3[samples];
                Vector3[] moonPts = new Vector3[samples];
                for (int i = 0; i < samples; i++)
                {
                    float h = (i / (float)(samples - 1)) * 24f;
                    Vector3 sDir = CloudSkyLiteBaker.EvaluateSunDirectionFromClock(h, tilt, az);
                    Vector3 mDir = autoOpp
                        ? (-sDir + new Vector3(0.08f, 0.14f, -0.06f)).normalized
                        : manualMoon.normalized;
                    float sDeg = Mathf.Asin(Mathf.Clamp(sDir.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float mDeg = Mathf.Asin(Mathf.Clamp(mDir.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float px = Mathf.Lerp(plot.x, plot.xMax, i / (float)(samples - 1));
                    sunPts[i] = new Vector3(px, MapY(sDeg), 0f);
                    moonPts[i] = new Vector3(px, MapY(mDeg), 0f);
                }

                Color prevHandle = Handles.color;
                if (moonOn)
                {
                    Handles.color = new Color(0.45f, 0.68f, 0.98f, 0.65f);
                    Handles.DrawAAPolyLine(1.8f, moonPts);
                }
                Handles.color = new Color(0.96f, 0.68f, 0.22f, 0.95f);
                Handles.DrawAAPolyLine(2.2f, sunPts);
                Handles.color = prevHandle;

                float curX = Mathf.Lerp(plot.x, plot.xMax, Mathf.Repeat(currentHours, 24f) / 24f);
                EditorGUI.DrawRect(new Rect(curX - 0.5f, plot.y, 1f, plot.height), new Color(1f, 1f, 1f, 0.35f));
                Vector3 curSun = CloudSkyLiteBaker.EvaluateSunDirectionFromClock(currentHours, tilt, az);
                float curDeg = Mathf.Asin(Mathf.Clamp(curSun.y, -1f, 1f)) * Mathf.Rad2Deg;
                DrawRoundedRect(new Rect(curX - 4f, MapY(curDeg) - 4f, 8f, 8f), AccentGold, 4f);
            }

            return scrubbed;
        }
    }
}
