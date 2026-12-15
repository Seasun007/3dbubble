using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 自动生成一套超轻量 YooAsset 资源加载测试套件（Sprite 图标、JSON 配置、WAV 音效、动态卡片预制体与交互式测试窗口 ResourceDemoUI）。
    /// </summary>
    public static class ResourceDemoSetup
    {
        private const string BadgePngPath = "Assets/AssetRaw/UIRaw/Raw/demo_badge_icon.png";
        private const string LevelCfgJsonPath = "Assets/AssetRaw/Configs/demo_level_cfg.json";
        private const string BeepWavPath = "Assets/AssetRaw/Audios/demo_beep.wav";
        private const string SpinCardPrefabPath = "Assets/AssetRaw/Effects/DemoSpinCard.prefab";
        private const string ResourceDemoUIPrefabPath = "Assets/AssetRaw/UI/ResourceDemoUI.prefab";
        internal const string DemoMainUIPrefabPath = "Assets/AssetRaw/UI/DemoMainUI.prefab";

        // 已关闭自动重生 Demo 资产；如需测试可通过菜单「SimpleFramework/示例与测试/一键生成或重置资源加载测试 Demo」手动触发
        private static void AutoEnsureDemoAssets()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                {
                    return;
                }

                if (AssetDatabase.LoadAssetAtPath<GameObject>(ResourceDemoUIPrefabPath) == null ||
                    AssetDatabase.LoadAssetAtPath<Sprite>(BadgePngPath) == null)
                {
                    GenerateOrResetDemoAssets(logMessage: true);
                    return;
                }

                // 自动修正已有 demo_beep.wav 的编码为跨端兼容 PCM（避免 WebGL 默认转 AAC 后在 Windows Editor WebPlayMode 下报 FMOD 格式不支持）
                if (AssetImporter.GetAtPath(BeepWavPath) is AudioImporter ai &&
                    ai.defaultSampleSettings.compressionFormat != AudioCompressionFormat.PCM)
                {
                    ApplyPcmAudioImporterSettings(ai);
                    // 标记旧 WebGL v1_0 包过期，下次点 Play 自动重打最新 AB
                    var cfg = AssetBundleBuildTool.LoadSavedConfig();
                    string oldVerDir = Path.Combine(AssetBundleBuildTool.ResolveOutputRoot(cfg.OutputRoot), cfg.BuildTarget.ToString(), cfg.PackageName, cfg.PackageVersion);
                    if (Directory.Exists(oldVerDir))
                    {
                        Directory.Delete(oldVerDir, true);
                    }
                }
            };
        }

        [MenuItem("SimpleFramework/示例与测试/一键生成或重置资源加载测试 Demo", priority = 55)]
        public static void GenerateDemoMenu()
        {
            GenerateOrResetDemoAssets(logMessage: true);
        }

        public static void GenerateOrResetDemoAssets(bool logMessage = true)
        {
            EnsureDir("Assets/AssetRaw/UIRaw/Raw");
            EnsureDir("Assets/AssetRaw/Configs");
            EnsureDir("Assets/AssetRaw/Audios");
            EnsureDir("Assets/AssetRaw/Effects");
            EnsureDir("Assets/AssetRaw/UI");

            ProjectBootstrapInitializer.EnsureDefaultYooCollectorPackage();

            CreateDemoBadgeSprite();
            CreateDemoConfigJson();
            CreateDemoBeepWav();
            CreateDemoSpinCardPrefab();
            CreateResourceDemoUIPrefab();
            CreateOrUpgradeDemoMainUIPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logMessage)
            {
                Debug.Log("<b><color=#2ECC71>[SimpleFramework] 资源加载测试 Demo 已生成就绪！直接运行主场景 (Ctrl+Shift+P) 点击【打开资源加载综合测试面板】即可体验。</color></b>");
            }
        }

        private static void CreateDemoBadgeSprite()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
            float maxR = size * 0.46f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    if (dist > maxR)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float t = dist / maxR;
                    // 金色外环 + 青蓝渐变内芯 + 十字高光星芒
                    Color inner = Color.Lerp(new Color(0.25f, 0.92f, 1.0f, 1f), new Color(0.12f, 0.42f, 0.88f, 1f), t);
                    Color ring = new Color(1.0f, 0.82f, 0.28f, 1f);
                    Color finalCol = t > 0.82f ? ring : inner;

                    float dx = Mathf.Abs(x - center.x);
                    float dy = Mathf.Abs(y - center.y);
                    if (t < 0.58f && (dx < 5f || dy < 5f) && (dx + dy < 38f))
                    {
                        finalCol = Color.Lerp(finalCol, Color.white, 0.85f);
                    }

                    // 边缘抗锯齿柔和过渡
                    float alpha = Mathf.Clamp01((maxR - dist) * 0.75f);
                    finalCol.a = alpha;
                    tex.SetPixel(x, y, finalCol);
                }
            }

            tex.Apply();
            byte[] pngBytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            File.WriteAllBytes(BadgePngPath, pngBytes);
            AssetDatabase.ImportAsset(BadgePngPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(BadgePngPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
        }

        private static void CreateDemoConfigJson()
        {
            const string json = "{\n" +
                                "  \"chapterId\": 101,\n" +
                                "  \"chapterName\": \"星海起航测试章\",\n" +
                                "  \"bossHp\": 25000,\n" +
                                "  \"dropGold\": 880,\n" +
                                "  \"preloadTag\": \"PRELOAD\"\n" +
                                "}";
            File.WriteAllText(LevelCfgJsonPath, json);
            AssetDatabase.ImportAsset(LevelCfgJsonPath, ImportAssetOptions.ForceUpdate);
        }

        private static void CreateDemoBeepWav()
        {
            const int sampleRate = 22050;
            const float durationSec = 0.14f;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSec);
            int subchunk2Size = sampleCount * 2; // 16-bit mono

            using var ms = new MemoryStream(44 + subchunk2Size);
            using var bw = new BinaryWriter(ms);

            // RIFF WAVE Header
            bw.Write(new[] { 'R', 'I', 'F', 'F' });
            bw.Write(36 + subchunk2Size);
            bw.Write(new[] { 'W', 'A', 'V', 'E' });
            bw.Write(new[] { 'f', 'm', 't', ' ' });
            bw.Write(16);
            bw.Write((short)1); // PCM
            bw.Write((short)1); // Mono
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(new[] { 'd', 'a', 't', 'a' });
            bw.Write(subchunk2Size);

            // 双音阶清脆 UI 提示音 (880Hz -> 1320Hz)
            for (int i = 0; i < sampleCount; i++)
            {
                float progress = (float)i / sampleCount;
                float freq = progress < 0.45f ? 880f : 1320f;
                float envelope = Mathf.Sin(progress * Mathf.PI); // 无爆音包络
                float wave = Mathf.Sin(2f * Mathf.PI * freq * i / sampleRate) * envelope * 0.45f;
                short pcm = (short)Mathf.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
                bw.Write(pcm);
            }

            File.WriteAllBytes(BeepWavPath, ms.ToArray());
            AssetDatabase.ImportAsset(BeepWavPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(BeepWavPath) is AudioImporter audioImporter)
            {
                ApplyPcmAudioImporterSettings(audioImporter);
            }
        }

        private static void ApplyPcmAudioImporterSettings(AudioImporter audioImporter)
        {
            audioImporter.forceToMono = true;
            var settings = audioImporter.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.preloadAudioData = true;
            audioImporter.defaultSampleSettings = settings;
            audioImporter.SaveAndReimport();
        }

        private static void CreateDemoSpinCardPrefab()
        {
            Font font = GetBuiltinFont();
            var cardGo = new GameObject("DemoSpinCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            cardGo.layer = UIModule.WINDOW_SHOW_LAYER;
            var rt = cardGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(130f, 130f);
            cardGo.GetComponent<Image>().color = new Color(0.22f, 0.62f, 0.94f, 0.95f);

            var labelGo = CreateText("m_textLabel", cardGo.transform, font, "#1", 26, FontStyle.Bold, Color.white);
            Stretch(labelGo.GetComponent<RectTransform>());

            PrefabUtility.SaveAsPrefabAsset(cardGo, SpinCardPrefabPath);
            UnityEngine.Object.DestroyImmediate(cardGo);
        }

        private static void CreateResourceDemoUIPrefab()
        {
            Font font = GetBuiltinFont();

            var root = new GameObject("ResourceDemoUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            root.layer = UIModule.WINDOW_SHOW_LAYER;
            Stretch(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.16f, 0.98f);

            var content = new GameObject("m_rectContent", typeof(RectTransform));
            content.layer = UIModule.WINDOW_SHOW_LAYER;
            content.transform.SetParent(root.transform, false);
            Stretch(content.GetComponent<RectTransform>());

            // 1. 顶部标题与关闭按钮
            var titleGo = CreateText("m_textTitle", content.transform, font, "YooAsset 资源加载测试台", 44, FontStyle.Bold, Color.white);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.5f, 0.93f);
            titleRt.anchorMax = new Vector2(0.5f, 0.93f);
            titleRt.sizeDelta = new Vector2(760f, 70f);

            var closeBtn = CreateButton("m_btnClose", content.transform, font, "返回", new Vector2(410f, 0f), new Vector2(160f, 72f), new Color(0.82f, 0.30f, 0.32f, 1f), 28);
            var closeRt = closeBtn.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.5f, 0.93f);
            closeRt.anchorMax = new Vector2(0.5f, 0.93f);

            // 2. 运行模式状态条
            var modeGo = CreateText("m_textModeInfo", content.transform, font, "当前模式: 检测中...", 26, FontStyle.Normal, new Color(0.45f, 0.88f, 0.98f, 1f));
            var modeRt = modeGo.GetComponent<RectTransform>();
            modeRt.anchorMin = new Vector2(0.5f, 0.87f);
            modeRt.anchorMax = new Vector2(0.5f, 0.87f);
            modeRt.sizeDelta = new Vector2(960f, 50f);

            // 3. 中部左侧：Sprite / 网络头像预览框
            var previewBg = new GameObject("PreviewPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            previewBg.layer = UIModule.WINDOW_SHOW_LAYER;
            previewBg.transform.SetParent(content.transform, false);
            var previewBgRt = previewBg.GetComponent<RectTransform>();
            previewBgRt.anchorMin = new Vector2(0.5f, 0.69f);
            previewBgRt.anchorMax = new Vector2(0.5f, 0.69f);
            previewBgRt.anchoredPosition = new Vector2(-300f, 0f);
            previewBgRt.sizeDelta = new Vector2(340f, 340f);
            previewBg.GetComponent<Image>().color = new Color(0.14f, 0.19f, 0.27f, 1f);

            var previewHint = CreateText("Hint", previewBg.transform, font, "Sprite / 网络头像预览", 22, FontStyle.Normal, new Color(0.68f, 0.75f, 0.85f, 1f));
            var previewHintRt = previewHint.GetComponent<RectTransform>();
            previewHintRt.anchorMin = new Vector2(0.5f, 0.88f);
            previewHintRt.anchorMax = new Vector2(0.5f, 0.88f);
            previewHintRt.sizeDelta = new Vector2(310f, 40f);

            var imgGo = new GameObject("m_imgPreview", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            imgGo.layer = UIModule.WINDOW_SHOW_LAYER;
            imgGo.transform.SetParent(previewBg.transform, false);
            var imgRt = imgGo.GetComponent<RectTransform>();
            imgRt.anchorMin = new Vector2(0.5f, 0.44f);
            imgRt.anchorMax = new Vector2(0.5f, 0.44f);
            imgRt.sizeDelta = new Vector2(210f, 210f);
            var previewImg = imgGo.GetComponent<Image>();
            previewImg.color = new Color(1f, 1f, 1f, 0.25f);
            previewImg.preserveAspect = true;

            // 4. 中部右侧：预制体实例化 & 对象池容器（带 GridLayoutGroup）
            var spawnPanel = new GameObject("SpawnPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            spawnPanel.layer = UIModule.WINDOW_SHOW_LAYER;
            spawnPanel.transform.SetParent(content.transform, false);
            var spawnPanelRt = spawnPanel.GetComponent<RectTransform>();
            spawnPanelRt.anchorMin = new Vector2(0.5f, 0.69f);
            spawnPanelRt.anchorMax = new Vector2(0.5f, 0.69f);
            spawnPanelRt.anchoredPosition = new Vector2(185f, 0f);
            spawnPanelRt.sizeDelta = new Vector2(590f, 340f);
            spawnPanel.GetComponent<Image>().color = new Color(0.14f, 0.19f, 0.27f, 1f);

            var spawnHint = CreateText("SpawnHint", spawnPanel.transform, font, "Prefab 实例化 / 对象池挂载区", 22, FontStyle.Normal, new Color(0.68f, 0.75f, 0.85f, 1f));
            var spawnHintRt = spawnHint.GetComponent<RectTransform>();
            spawnHintRt.anchorMin = new Vector2(0.5f, 0.90f);
            spawnHintRt.anchorMax = new Vector2(0.5f, 0.90f);
            spawnHintRt.sizeDelta = new Vector2(540f, 36f);

            var spawnRoot = new GameObject("m_rectSpawnRoot", typeof(RectTransform), typeof(GridLayoutGroup));
            spawnRoot.layer = UIModule.WINDOW_SHOW_LAYER;
            spawnRoot.transform.SetParent(spawnPanel.transform, false);
            var spawnRootRt = spawnRoot.GetComponent<RectTransform>();
            spawnRootRt.anchorMin = new Vector2(0.5f, 0.42f);
            spawnRootRt.anchorMax = new Vector2(0.5f, 0.42f);
            spawnRootRt.sizeDelta = new Vector2(550f, 260f);

            var grid = spawnRoot.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(122f, 118f);
            grid.spacing = new Vector2(12f, 12f);
            grid.childAlignment = TextAnchor.MiddleCenter;

            // 5. 日志结果输出面板
            var logBg = new GameObject("LogPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            logBg.layer = UIModule.WINDOW_SHOW_LAYER;
            logBg.transform.SetParent(content.transform, false);
            var logBgRt = logBg.GetComponent<RectTransform>();
            logBgRt.anchorMin = new Vector2(0.5f, 0.44f);
            logBgRt.anchorMax = new Vector2(0.5f, 0.44f);
            logBgRt.sizeDelta = new Vector2(960f, 220f);
            logBg.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.10f, 0.95f);

            var logTextGo = CreateText("m_textLog", logBg.transform, font, "点击下方按钮测试各项资源加载、对象池复用、网络头像缓存与句柄卸载...", 25, FontStyle.Normal, new Color(0.88f, 0.94f, 0.98f, 1f));
            var logTxt = logTextGo.GetComponent<Text>();
            logTxt.alignment = TextAnchor.UpperLeft;
            var logTxtRt = logTextGo.GetComponent<RectTransform>();
            logTxtRt.anchorMin = Vector2.zero;
            logTxtRt.anchorMax = Vector2.one;
            logTxtRt.offsetMin = new Vector2(24f, 18f);
            logTxtRt.offsetMax = new Vector2(-24f, -18f);

            // 6. 底部 6 个双列测试按钮
            Vector2 btnSize = new Vector2(465f, 96f);
            CreateAnchoredButton("m_btnLoadSprite", content.transform, font, "1. 加载 Sprite 图标 + 播音效", new Vector2(-248f, 0f), 0.28f, btnSize, new Color(0.18f, 0.62f, 0.90f, 1f));
            CreateAnchoredButton("m_btnLoadConfig", content.transform, font, "2. 读取 JSON 配置 (PRELOAD)", new Vector2(248f, 0f), 0.28f, btnSize, new Color(0.20f, 0.72f, 0.56f, 1f));

            CreateAnchoredButton("m_btnSpawnDirect", content.transform, font, "3. 实例化 Prefab (自动释放句柄)", new Vector2(-248f, 0f), 0.19f, btnSize, new Color(0.54f, 0.42f, 0.88f, 1f));
            CreateAnchoredButton("m_btnSpawnPool", content.transform, font, "4. 对象池生成 / 回收复用测试", new Vector2(248f, 0f), 0.19f, btnSize, new Color(0.88f, 0.58f, 0.18f, 1f));

            CreateAnchoredButton("m_btnLoadAvatar", content.transform, font, "5. 网络图片加载 + LRU 缓存", new Vector2(-248f, 0f), 0.10f, btnSize, new Color(0.16f, 0.68f, 0.74f, 1f));
            CreateAnchoredButton("m_btnUnloadAll", content.transform, font, "6. 销毁全部 & 卸载未用 AB", new Vector2(248f, 0f), 0.10f, btnSize, new Color(0.78f, 0.30f, 0.34f, 1f));

            PrefabUtility.SaveAsPrefabAsset(root, ResourceDemoUIPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
        }

        internal static void CreateOrUpgradeDemoMainUIPrefab()
        {
            Font font = GetBuiltinFont();

            var root = new GameObject("DemoMainUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            root.layer = UIModule.WINDOW_SHOW_LAYER;
            Stretch(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = new Color(0.12f, 0.15f, 0.21f, 1f);

            var content = new GameObject("m_rectContent", typeof(RectTransform));
            content.layer = UIModule.WINDOW_SHOW_LAYER;
            content.transform.SetParent(root.transform, false);
            Stretch(content.GetComponent<RectTransform>());

            var titleGo = CreateText("m_textTitle", content.transform, font, "SimpleFramework Ready", 54, FontStyle.Bold, Color.white);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.5f, 0.78f);
            titleRt.anchorMax = new Vector2(0.5f, 0.78f);
            titleRt.sizeDelta = new Vector2(900f, 100f);

            var infoGo = CreateText("m_textInfo", content.transform, font, "框架就绪", 30, FontStyle.Normal, new Color(0.78f, 0.86f, 0.96f, 1f));
            var infoRt = infoGo.GetComponent<RectTransform>();
            infoRt.anchorMin = new Vector2(0.5f, 0.62f);
            infoRt.anchorMax = new Vector2(0.5f, 0.62f);
            infoRt.sizeDelta = new Vector2(920f, 160f);

            Vector2 mainBtnSize = new Vector2(680f, 112f);
            CreateButton("m_btnOpenResDemo", content.transform, font, "打开【YooAsset 资源加载测试面板】", new Vector2(0f, -20f), mainBtnSize, new Color(0.92f, 0.54f, 0.16f, 1f), 32);
            CreateButton("m_btnTestAd", content.transform, font, "测试激励视频 SDK & 本地存档", new Vector2(0f, -165f), mainBtnSize, new Color(0.20f, 0.66f, 0.92f, 1f), 32);
            CreateButton("m_btnTestEvent", content.transform, font, "测试零 GC 事件 & 买量打点", new Vector2(0f, -310f), mainBtnSize, new Color(0.22f, 0.76f, 0.52f, 1f), 32);

            PrefabUtility.SaveAsPrefabAsset(root, DemoMainUIPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void EnsureDir(string path)
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        }

        private static Font GetBuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }

        private static GameObject CreateText(string name, Transform parent, Font font, string content, int fontSize, FontStyle style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.layer = UIModule.WINDOW_SHOW_LAYER;
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = color;
            return go;
        }

        private static GameObject CreateButton(string name, Transform parent, Font font, string label, Vector2 anchoredPos, Vector2 size, Color bgColor, int fontSize)
        {
            var btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(UIButtonSuper));
            btnGo.layer = UIModule.WINDOW_SHOW_LAYER;
            btnGo.transform.SetParent(parent, false);
            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            btnGo.GetComponent<Image>().color = bgColor;

            var txtGo = CreateText("Text", btnGo.transform, font, label, fontSize, FontStyle.Bold, Color.white);
            Stretch(txtGo.GetComponent<RectTransform>());
            return btnGo;
        }

        private static void CreateAnchoredButton(string name, Transform parent, Font font, string label, Vector2 offset, float anchorY, Vector2 size, Color bgColor)
        {
            var btn = CreateButton(name, parent, font, label, offset, size, bgColor, 26);
            var rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, anchorY);
            rt.anchorMax = new Vector2(0.5f, anchorY);
            rt.anchoredPosition = offset;
        }
    }
}
