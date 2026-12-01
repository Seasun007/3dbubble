using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using YooAsset.Editor;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 一键生成/修复初始工程所需配置资产、YooAsset 收集规则、默认 UI 预制体与 main.unity 主启动场景。
    /// </summary>
    public static class ProjectBootstrapInitializer
    {
        private const string FrameworkSettingsPath = "Assets/Resources/FrameworkSettings.asset";
        private const string SDKConfigAssetPath = "Assets/Resources/SDKConfigAsset.asset";
        private const string LoadUpdatePrefabPath = "Assets/Launcher/Resources/UIWindow/LoadUpdateUI.prefab";
        private const string DemoMainUIPrefabPath = "Assets/AssetRaw/UI/DemoMainUI.prefab";
        private const string CollectorXmlPath = "Assets/Editor/AssetBundleCollector/AssetBundleCollectorConfig.xml";
        private const string MainScenePath = "Assets/Scenes/main.unity";

        [InitializeOnLoadMethod]
        private static void AutoInitializeOnFirstImport()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                {
                    return;
                }
                if (AssetDatabase.LoadAssetAtPath<FrameworkSettings>(FrameworkSettingsPath) == null ||
                    AssetDatabase.LoadAssetAtPath<SDKConfig>(SDKConfigAssetPath) == null ||
                    AssetDatabase.LoadAssetAtPath<GameObject>(DemoMainUIPrefabPath) == null)
                {
                    InitializeProjectInteractive();
                }
            };
        }

        [MenuItem("SimpleFramework/初始化或修复默认工程配置与主场景", priority = 2)]
        public static void InitializeProjectInteractive()
        {
            InitializeProjectInternal();
            Debug.Log("<b><color=#2ECC71>[SimpleFramework] 默认配置、YooAsset 收集规则、UI 预制体及 main.unity 主场景已全部就绪！</color></b>");
        }

        /// <summary>
        /// 供命令行 Unity -batchmode -executeMethod 调用的自动化构建初始化入口。
        /// </summary>
        public static void InitializeProjectBatch()
        {
            InitializeProjectInternal();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void InitializeProjectInternal()
        {
            EnsureDirectory("Assets/Resources");
            EnsureDirectory("Assets/Launcher/Resources/UIWindow");
            EnsureDirectory("Assets/AssetRaw/UI");
            EnsureDirectory("Assets/Scenes");

            // 1. FrameworkSettings.asset
            if (AssetDatabase.LoadAssetAtPath<FrameworkSettings>(FrameworkSettingsPath) == null)
            {
                var settings = ScriptableObject.CreateInstance<FrameworkSettings>();
                AssetDatabase.CreateAsset(settings, FrameworkSettingsPath);
            }

            // 2. SDKConfigAsset.asset
            var sdkCfg = AssetDatabase.LoadAssetAtPath<SDKConfig>(SDKConfigAssetPath);
            if (sdkCfg == null)
            {
                sdkCfg = ScriptableObject.CreateInstance<SDKConfig>();
                sdkCfg.SyncWithEnum();
                AssetDatabase.CreateAsset(sdkCfg, SDKConfigAssetPath);
            }
            else
            {
                sdkCfg.SyncWithEnum();
                EditorUtility.SetDirty(sdkCfg);
            }

            // 3. 自动创建 YooAsset DefaultPackage 收集规则，使 EditorSimulateMode 开箱即用
            EnsureDefaultYooCollectorPackage();

            // 4. 创建首屏 LoadUpdateUI.prefab
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LoadUpdatePrefabPath) == null)
            {
                CreateLoadUpdatePrefab();
            }

            // 5. 创建示例 DemoMainUI 与资源加载测试套件
            if (AssetDatabase.LoadAssetAtPath<GameObject>(DemoMainUIPrefabPath) == null)
            {
                ResourceDemoSetup.GenerateOrResetDemoAssets(logMessage: false);
            }

            // 6. 创建并配置 main.unity 启动场景（含 UIRoot、Main Camera、EventSystem、GameEntry）
            CreateOrUpdateMainScene();

            // 7. 默认置为 EditorSimulateMode
            if (!EditorPrefs.HasKey(FrameworkSettings.EditorPlayModePrefKey))
            {
                EditorPrefs.SetInt(FrameworkSettings.EditorPlayModePrefKey, (int)YooAsset.EPlayMode.EditorSimulateMode);
            }

            AssetDatabase.SaveAssets();
        }

        private static void CreateLoadUpdatePrefab()
        {
            Font font = GetBuiltinFont();

            var root = new GameObject("LoadUpdateUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            StretchFull(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = new Color(0.09f, 0.11f, 0.15f, 1f);

            var titleGo = CreateTextNode("Title", root.transform, font, "SimpleFramework", 52, FontStyle.Bold, Color.white);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.5f, 0.58f);
            titleRt.anchorMax = new Vector2(0.5f, 0.58f);
            titleRt.sizeDelta = new Vector2(820f, 100f);

            var sliderGo = new GameObject("m_sliderPro", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(root.transform, false);
            var sliderRt = sliderGo.GetComponent<RectTransform>();
            sliderRt.anchorMin = new Vector2(0.5f, 0.22f);
            sliderRt.anchorMax = new Vector2(0.5f, 0.22f);
            sliderRt.sizeDelta = new Vector2(760f, 30f);

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bgGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(bgGo.GetComponent<RectTransform>());
            bgGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.16f);

            var fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(fillAreaGo.GetComponent<RectTransform>());

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            StretchFull(fillRt);
            fillGo.GetComponent<Image>().color = new Color(0.24f, 0.72f, 0.96f, 1f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.interactable = false;
            slider.transition = Selectable.Transition.None;
            slider.fillRect = fillRt;
            slider.value = 0f;

            var tipsGo = CreateTextNode("m_textTips", root.transform, font, "正在连接游戏世界...", 28, FontStyle.Normal, new Color(0.82f, 0.86f, 0.92f, 1f));
            var tipsRt = tipsGo.GetComponent<RectTransform>();
            tipsRt.anchorMin = new Vector2(0.5f, 0.16f);
            tipsRt.anchorMax = new Vector2(0.5f, 0.16f);
            tipsRt.sizeDelta = new Vector2(820f, 60f);

            PrefabUtility.SaveAsPrefabAsset(root, LoadUpdatePrefabPath);
            Object.DestroyImmediate(root);
        }

        private static void CreateDemoMainUIPrefab()
        {
            Font font = GetBuiltinFont();

            var root = new GameObject("DemoMainUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            StretchFull(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = new Color(0.12f, 0.15f, 0.21f, 1f);

            var content = new GameObject("m_rectContent", typeof(RectTransform));
            content.transform.SetParent(root.transform, false);
            StretchFull(content.GetComponent<RectTransform>());

            var titleGo = CreateTextNode("m_textTitle", content.transform, font, "SimpleFramework Ready", 54, FontStyle.Bold, Color.white);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.5f, 0.75f);
            titleRt.anchorMax = new Vector2(0.5f, 0.75f);
            titleRt.sizeDelta = new Vector2(900f, 100f);

            var infoGo = CreateTextNode("m_textInfo", content.transform, font, "框架就绪", 30, FontStyle.Normal, new Color(0.78f, 0.86f, 0.96f, 1f));
            var infoRt = infoGo.GetComponent<RectTransform>();
            infoRt.anchorMin = new Vector2(0.5f, 0.58f);
            infoRt.anchorMax = new Vector2(0.5f, 0.58f);
            infoRt.sizeDelta = new Vector2(920f, 160f);

            CreateButtonNode("m_btnTestAd", content.transform, font, "测试激励视频 SDK & 存档", new Vector2(0f, -80f), new Color(0.20f, 0.66f, 0.92f, 1f));
            CreateButtonNode("m_btnTestEvent", content.transform, font, "测试零 GC 事件 & 买量打点", new Vector2(0f, -230f), new Color(0.22f, 0.76f, 0.52f, 1f));

            PrefabUtility.SaveAsPrefabAsset(root, DemoMainUIPrefabPath);
            Object.DestroyImmediate(root);
        }

        private static void CreateOrUpdateMainScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Main Camera
            var mainCamGo = new GameObject("Main Camera");
            mainCamGo.tag = "MainCamera";
            var mainCam = mainCamGo.AddComponent<Camera>();
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 1f);
            mainCam.cullingMask = ~(1 << UIModule.WINDOW_SHOW_LAYER);
            mainCam.orthographic = true;
            mainCam.depth = 0f;
            mainCamGo.AddComponent<AudioListener>();

            // 2. UIRoot (UICamera + UICanvas 1080x1920 + EventSystem)
            var uiRootGo = new GameObject("UIRoot");
            var uiCamGo = new GameObject("UICamera");
            uiCamGo.transform.SetParent(uiRootGo.transform, false);
            var uiCam = uiCamGo.AddComponent<Camera>();
            uiCam.clearFlags = CameraClearFlags.Depth;
            uiCam.cullingMask = 1 << UIModule.WINDOW_SHOW_LAYER;
            uiCam.orthographic = true;
            uiCam.depth = 100f;

            var canvasGo = new GameObject("UICanvas", typeof(RectTransform));
            canvasGo.layer = UIModule.WINDOW_SHOW_LAYER;
            canvasGo.transform.SetParent(uiRootGo.transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = uiCam;
            canvas.planeDistance = 100f;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var esGo = new GameObject("EventSystem");
            esGo.transform.SetParent(uiRootGo.transform, false);
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();

            // 3. GameEntry 启动节点（通过反射获取 Assembly-CSharp 中的 GameEntry 类型，保持 Editor 程序集零反向依赖）
            var entryGo = new GameObject("GameEntry");
            System.Type entryType = FindTypeInLoadedAssemblies("GameEntry");
            if (entryType != null)
            {
                entryGo.AddComponent(entryType);
            }

            EditorSceneManager.SaveScene(scene, MainScenePath);

            // 写入 Build Settings
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
        }

        private static System.Type FindTypeInLoadedAssemblies(string typeName)
        {
            foreach (Assembly asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t != null) return t;
            }
            return null;
        }

        internal static void EnsureDefaultYooCollectorPackage()
        {
            var setting = AssetBundleCollectorSettingData.Setting;
            if (setting == null) return;
            if (setting.Packages.Exists(p => p.PackageName == "DefaultPackage")) return;

            AssetBundleCollectorSettingData.ModifyUniqueBundleName(true);
            var pkg = AssetBundleCollectorSettingData.CreatePackage("DefaultPackage");
            pkg.PackageDesc = "SimpleFramework 默认主资源包";
            pkg.EnableAddressable = true;
            pkg.SupportExtensionless = true;

            AddCollectorGroup(pkg, "Audios", "Assets/AssetRaw/Audios", nameof(CollectAll), "");
            AddCollectorGroup(pkg, "Configs", "Assets/AssetRaw/Configs", nameof(CollectAll), "PRELOAD");
            AddCollectorGroup(pkg, "Effects", "Assets/AssetRaw/Effects", nameof(CollectAll), "");
            AddCollectorGroup(pkg, "Fonts", "Assets/AssetRaw/Fonts", nameof(CollectAll), "PRELOAD");
            AddCollectorGroup(pkg, "Scenes", "Assets/AssetRaw/Scenes", nameof(CollectScene), "");
            AddCollectorGroup(pkg, "UI", "Assets/AssetRaw/UI", nameof(CollectPrefab), "");

            var uiRawGroup = AssetBundleCollectorSettingData.CreateGroup(pkg, "UIRaw");
            AssetBundleCollectorSettingData.CreateCollector(uiRawGroup, new AssetBundleCollector
            {
                CollectPath = "Assets/AssetRaw/UIRaw/Atlas",
                CollectorType = ECollectorType.MainAssetCollector,
                AddressRuleName = nameof(AddressByFileName),
                PackRuleName = nameof(PackDirectory),
                FilterRuleName = nameof(CollectAll),
            });
            AssetBundleCollectorSettingData.CreateCollector(uiRawGroup, new AssetBundleCollector
            {
                CollectPath = "Assets/AssetRaw/UIRaw/Raw",
                CollectorType = ECollectorType.MainAssetCollector,
                AddressRuleName = nameof(AddressByFileName),
                PackRuleName = nameof(PackDirectory),
                FilterRuleName = nameof(CollectAll),
            });

            AssetBundleCollectorSettingData.FixFile();
            AssetBundleCollectorSettingData.SaveFile();
        }

        private static void AddCollectorGroup(AssetBundleCollectorPackage pkg, string groupName, string path, string filterRule, string tags)
        {
            EnsureDirectory(path);
            var group = AssetBundleCollectorSettingData.CreateGroup(pkg, groupName);
            AssetBundleCollectorSettingData.CreateCollector(group, new AssetBundleCollector
            {
                CollectPath = path,
                CollectorType = ECollectorType.MainAssetCollector,
                AddressRuleName = nameof(AddressByFileName),
                PackRuleName = nameof(PackDirectory),
                FilterRuleName = filterRule,
                AssetTags = tags,
            });
        }

        private static void EnsureDirectory(string assetPath)
        {
            if (!Directory.Exists(assetPath))
            {
                Directory.CreateDirectory(assetPath);
            }
        }

        private static Font GetBuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }

        private static GameObject CreateTextNode(string name, Transform parent, Font font, string content, int fontSize, FontStyle style, Color color)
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

        private static GameObject CreateButtonNode(string name, Transform parent, Font font, string label, Vector2 anchoredPos, Color bgColor)
        {
            var btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(UIButtonSuper));
            btnGo.layer = UIModule.WINDOW_SHOW_LAYER;
            btnGo.transform.SetParent(parent, false);
            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(620f, 108f);
            btnGo.GetComponent<Image>().color = bgColor;

            var txtGo = CreateTextNode("Text", btnGo.transform, font, label, 32, FontStyle.Bold, Color.white);
            StretchFull(txtGo.GetComponent<RectTransform>());
            return btnGo;
        }
    }
}
