using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 全平台（微信/抖音 WebGL + Android APK + iOS）极限代码裁剪、泛型共享瘦身与无用 Shader 变体剥离器。
    /// </summary>
    public sealed class BuildStripOptimizer : IPreprocessShaders
    {
        private const string AppliedPrefKey = "SimpleFramework.BuildStripApplied.v2";

        public int callbackOrder => 0;

        [InitializeOnLoadMethod]
        private static void AutoApplyOnceOnLoad()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                {
                    return;
                }
                if (!EditorPrefs.GetBool(AppliedPrefKey, false))
                {
                    ApplyAllPlatformOptimizations();
                    EditorPrefs.SetBool(AppliedPrefKey, true);
                }
            };
        }

        [MenuItem("SimpleFramework/包体与裁剪优化/一键应用最小包体与极速启动配置 (WebGL + APK + iOS)", priority = 40)]
        public static void ApplyAllPlatformOptimizations()
        {
            // 0. 颜色空间设为 Gamma（兼容微信/抖音 WebGL 1.0+2.0 双端转换器，避免 Incompatible color space 报错，且移动端 UI 性能更优）
            PlayerSettings.colorSpace = ColorSpace.Gamma;

            // 1. 引擎底层 C++ 模块裁剪与网格通道瘦身
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.bakeCollisionMeshes = false;
            PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            PlayerSettings.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);

            // 2. 关闭 Unity 默认启动 Logo 闪屏等待（首屏直达，省去约 2 秒空等）
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;

            // 3. WebGL（微信小游戏 / 抖音小游戏）极限 WASM 体积裁剪
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.WebGL, Il2CppCompilerConfiguration.Master);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.dataCaching = true;

            // 4. Android APK 最小包体配置（IL2CPP + High 裁剪 + OptimizeSize 泛型共享 + 仅保留 64位 ARM64 省一半 so 体积）
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Android, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            // 5. iOS 最小包体配置（IL2CPP + High 裁剪 + OptimizeSize 泛型共享）
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.iOS, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.iOS, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.iOS, Il2CppCodeGeneration.OptimizeSize);

            // 6. GraphicsSettings 剥离烘焙光照贴图、雾效与无用 Instancing 变体，减小首包内置 Shader 并加速首屏编译
            OptimizeGraphicsShaderSettings();

            AssetDatabase.SaveAssets();
            Debug.Log("<b><color=#2ECC71>[BuildStripOptimizer] 已应用全平台(WebGL/APK/iOS) High 代码裁剪、IL2CPP OptimizeSize 泛型共享、关闭 Splash 闪屏与 Shader 变体精简！</color></b>");
        }

        private static void OptimizeGraphicsShaderSettings()
        {
            Object graphicsAsset = GraphicsSettings.GetGraphicsSettings();
            if (graphicsAsset == null) return;

            using var so = new SerializedObject(graphicsAsset);

            // 开启手动剥离全部 Lightmap 与 Fog 变体（小游戏/轻量手游通常不使用实时雾和烘焙光照贴图，可按需在 Graphics 面板打开）
            SetIntProp(so, "m_LightmapStripping", 1);
            SetIntProp(so, "m_LightmapKeepPlain", 0);
            SetIntProp(so, "m_LightmapKeepDirCombined", 0);
            SetIntProp(so, "m_LightmapKeepDynamicPlain", 0);
            SetIntProp(so, "m_LightmapKeepDynamicDirCombined", 0);
            SetIntProp(so, "m_LightmapKeepShadowMask", 0);
            SetIntProp(so, "m_LightmapKeepSubtractive", 0);

            SetIntProp(so, "m_FogStripping", 1);
            SetIntProp(so, "m_FogKeepLinear", 0);
            SetIntProp(so, "m_FogKeepExp", 0);
            SetIntProp(so, "m_FogKeepExp2", 0);

            // StripUnused Instancing Variants
            SetIntProp(so, "m_InstancingStripping", 1);

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(graphicsAsset);
        }

        private static void SetIntProp(SerializedObject so, string propName, int val)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.intValue = val;
        }

        /// <summary>
        /// 打包构建期自动过滤 Debug / Editor 残留 Shader 变体。
        /// </summary>
        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (data == null || data.Count == 0) return;
            ShaderKeyword debugKeyword = new ShaderKeyword("DEBUG");
            for (int i = data.Count - 1; i >= 0; i--)
            {
                if (data[i].shaderKeywordSet.IsEnabled(debugKeyword))
                {
                    data.RemoveAt(i);
                }
            }
        }
    }
}
