using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SimpleFramework.Editor
{
    public enum UIFieldCodeStyle
    {
        UnderscorePrefix, // _btnStart
        MPrefix,          // m_btnStart
    }

    [Serializable]
    public class UIGenerateRule
    {
        public string Prefix;
        public string ComponentTypeName;
        public bool IsWidget;

        public UIGenerateRule(string prefix, string componentTypeName, bool isWidget = false)
        {
            Prefix = prefix;
            ComponentTypeName = componentTypeName;
            IsWidget = isWidget;
        }
    }

    [CreateAssetMenu(fileName = "UIScriptGeneratorSetting", menuName = "SimpleFramework/UIScriptGeneratorSetting")]
    public sealed class UIScriptGeneratorSetting : ScriptableObject
    {
        public string DefaultNamespace = "GameLogic";
        public string WidgetStopPrefix = "m_item";
        public UIFieldCodeStyle CodeStyle = UIFieldCodeStyle.UnderscorePrefix;

        public List<UIGenerateRule> Rules = new List<UIGenerateRule>
        {
            new UIGenerateRule("m_go", "GameObject"),
            new UIGenerateRule("m_item", "GameObject"),
            new UIGenerateRule("m_tf", "Transform"),
            new UIGenerateRule("m_rect", "RectTransform"),
            new UIGenerateRule("m_text", "Text"),
            new UIGenerateRule("m_btn", "Button"),
            new UIGenerateRule("m_sbtn", "UIButtonSuper"),
            new UIGenerateRule("m_img", "Image"),
            new UIGenerateRule("m_rimg", "RawImage"),
            new UIGenerateRule("m_scrollBar", "Scrollbar"),
            new UIGenerateRule("m_scroll", "ScrollRect"),
            new UIGenerateRule("m_input", "InputField"),
            new UIGenerateRule("m_grid", "GridLayoutGroup"),
            new UIGenerateRule("m_hlay", "HorizontalLayoutGroup"),
            new UIGenerateRule("m_vlay", "VerticalLayoutGroup"),
            new UIGenerateRule("m_slider", "Slider"),
            new UIGenerateRule("m_group", "ToggleGroup"),
            new UIGenerateRule("m_canvasGroup", "CanvasGroup"),
            new UIGenerateRule("m_toggle", "Toggle"),
            new UIGenerateRule("m_tmp", "TextMeshProUGUI"),
            new UIGenerateRule("m_tmpInput", "TMP_InputField"),
            new UIGenerateRule("m_tmpDropdown", "TMP_Dropdown"),
        };

        private static UIScriptGeneratorSetting _cached;
        public static UIScriptGeneratorSetting Instance
        {
            get
            {
                if (_cached == null)
                {
                    string[] guids = AssetDatabase.FindAssets("t:UIScriptGeneratorSetting");
                    if (guids.Length > 0)
                    {
                        _cached = AssetDatabase.LoadAssetAtPath<UIScriptGeneratorSetting>(AssetDatabase.GUIDToAssetPath(guids[0]));
                    }
                    else
                    {
                        _cached = CreateInstance<UIScriptGeneratorSetting>();
                    }
                }
                return _cached;
            }
        }
    }

    /// <summary>
    /// 节点前缀自动生成纯 C# UIWindow / UIWidget 绑定代码至剪贴板（保留原有 Hierarchy 右键工作流手感）。
    /// </summary>
    public static class UIScriptGenerator
    {
        [MenuItem("GameObject/ScriptGenerator/UIProperty (仅成员绑定)", false, 41)]
        public static void GeneratePropertyOnly() => GenerateToClipboard(false, false);

        [MenuItem("GameObject/ScriptGenerator/UIPropertyAndListener (完整窗口类+事件)", false, 42)]
        public static void GenerateFullClass() => GenerateToClipboard(true, false);

        [MenuItem("GameObject/ScriptGenerator/UIPropertyAndListener - UniTask", false, 43)]
        public static void GenerateFullClassUniTask() => GenerateToClipboard(true, true);

        private static void GenerateToClipboard(bool fullClass, bool useUniTask)
        {
            Transform root = Selection.activeTransform;
            if (root == null)
            {
                Debug.LogWarning("[UIScriptGenerator] 请先在 Hierarchy 或 Prefab 视图中选中 UI 根节点！");
                return;
            }

            var setting = UIScriptGeneratorSetting.Instance;
            var sbVar = new StringBuilder();
            var sbBind = new StringBuilder();
            var sbListener = new StringBuilder();
            var sbCallbacks = new StringBuilder();
            bool usesTmp = false;

            Traverse(root, root, setting, sbVar, sbBind, sbListener, sbCallbacks, useUniTask, ref usesTmp);

            var sbOut = new StringBuilder();
            if (fullClass)
            {
                if (useUniTask) sbOut.AppendLine("using Cysharp.Threading.Tasks;");
                if (usesTmp) sbOut.AppendLine("using TMPro;");
                sbOut.AppendLine("using UnityEngine;");
                sbOut.AppendLine("using UnityEngine.UI;");
                sbOut.AppendLine("using SimpleFramework;");
                sbOut.AppendLine();
                sbOut.AppendLine($"namespace {setting.DefaultNamespace}");
                sbOut.AppendLine("{");

                bool isWidget = root.name.StartsWith("m_item", StringComparison.Ordinal) || root.name.StartsWith("_item", StringComparison.Ordinal);
                if (isWidget)
                {
                    string widgetClassName = root.name.Replace("m_item", string.Empty).Replace("_item", string.Empty);
                    if (string.IsNullOrEmpty(widgetClassName)) widgetClassName = "NewUIWidget";
                    sbOut.AppendLine($"\tpublic class {widgetClassName} : UIWidget");
                }
                else
                {
                    sbOut.AppendLine($"\t[Window(UILayer.UI, location: \"{root.name}\")]");
                    sbOut.AppendLine($"\tpublic class {root.name} : UIWindow");
                }
                sbOut.AppendLine("\t{");
            }

            sbOut.AppendLine("\t\t#region 脚本工具生成的代码");
            sbOut.AppendLine();
            sbOut.Append(sbVar);
            sbOut.AppendLine();
            sbOut.AppendLine("\t\tprotected override void ScriptGenerator()");
            sbOut.AppendLine("\t\t{");
            sbOut.Append(sbBind);
            sbOut.Append(sbListener);
            sbOut.AppendLine("\t\t}");
            sbOut.AppendLine();
            sbOut.Append("\t\t#endregion");

            if (fullClass)
            {
                sbOut.AppendLine();
                sbOut.AppendLine();
                sbOut.AppendLine("\t\t#region 事件回调");
                sbOut.Append(sbCallbacks);
                sbOut.AppendLine("\t\t#endregion");
                sbOut.AppendLine("\t}");
                sbOut.AppendLine("}");
            }

            GUIUtility.systemCopyBuffer = sbOut.ToString();
            Debug.Log($"<b><color=#2ECC71>[UIScriptGenerator] [{root.name}] UI 绑定代码已复制到剪贴板！</color></b>");
        }

        private static void Traverse(
            Transform root,
            Transform current,
            UIScriptGeneratorSetting setting,
            StringBuilder sbVar,
            StringBuilder sbBind,
            StringBuilder sbListener,
            StringBuilder sbCallbacks,
            bool useUniTask,
            ref bool usesTmp)
        {
            for (int i = 0; i < current.childCount; i++)
            {
                Transform child = current.GetChild(i);
                EmitNode(root, child, setting, sbVar, sbBind, sbListener, sbCallbacks, useUniTask, ref usesTmp);

                if (!string.IsNullOrEmpty(setting.WidgetStopPrefix) && child.name.StartsWith(setting.WidgetStopPrefix, StringComparison.Ordinal))
                {
                    continue;
                }
                Traverse(root, child, setting, sbVar, sbBind, sbListener, sbCallbacks, useUniTask, ref usesTmp);
            }
        }

        private static void EmitNode(
            Transform root,
            Transform child,
            UIScriptGeneratorSetting setting,
            StringBuilder sbVar,
            StringBuilder sbBind,
            StringBuilder sbListener,
            StringBuilder sbCallbacks,
            bool useUniTask,
            ref bool usesTmp)
        {
            string rawName = child.name;
            // 按最长前缀优先匹配，防止 m_tmpInput 被 m_tmp 截胡
            UIGenerateRule matched = null;
            for (int i = 0; i < setting.Rules.Count; i++)
            {
                var r = setting.Rules[i];
                if (rawName.StartsWith(r.Prefix, StringComparison.Ordinal))
                {
                    if (matched == null || r.Prefix.Length > matched.Prefix.Length)
                    {
                        matched = r;
                    }
                }
            }

            if (matched == null) return;
            if (matched.ComponentTypeName.StartsWith("TMP_", StringComparison.Ordinal) || matched.ComponentTypeName == "TextMeshProUGUI")
            {
                usesTmp = true;
            }

            string fieldName = FormatFieldName(rawName, setting.CodeStyle);
            string relPath = GetRelativePath(child, root);

            sbVar.AppendLine($"\t\tprivate {matched.ComponentTypeName} {fieldName};");
            if (matched.ComponentTypeName == "Transform")
            {
                sbBind.AppendLine($"\t\t\t{fieldName} = FindChild(\"{relPath}\");");
            }
            else if (matched.ComponentTypeName == "GameObject")
            {
                sbBind.AppendLine($"\t\t\t{fieldName} = FindChild(\"{relPath}\").gameObject;");
            }
            else if (matched.IsWidget)
            {
                sbBind.AppendLine($"\t\t\t{fieldName} = CreateWidget<{matched.ComponentTypeName}>(\"{relPath}\");");
            }
            else
            {
                sbBind.AppendLine($"\t\t\t{fieldName} = FindChildComponent<{matched.ComponentTypeName}>(\"{relPath}\");");
            }

            if (matched.ComponentTypeName is "Button" or "UIButtonSuper")
            {
                string suffix = StripKnownPrefix(fieldName, "btn", "sbtn");
                string fn = $"OnClick{suffix}Btn";
                sbListener.AppendLine($"\t\t\t{fieldName}.onClick.RemoveAllListeners();");
                if (useUniTask)
                {
                    sbListener.AppendLine($"\t\t\t{fieldName}.onClick.AddListener(UniTask.UnityAction({fn}));");
                    sbCallbacks.AppendLine($"\t\tprivate async UniTaskVoid {fn}()");
                    sbCallbacks.AppendLine("\t\t{\n\t\t\tawait UniTask.Yield();\n\t\t}");
                }
                else
                {
                    sbListener.AppendLine($"\t\t\t{fieldName}.onClick.AddListener({fn});");
                    sbCallbacks.AppendLine($"\t\tprivate void {fn}()\n\t\t{{\n\t\t}}");
                }
            }
            else if (matched.ComponentTypeName == "Toggle")
            {
                string suffix = StripKnownPrefix(fieldName, "toggle");
                string fn = $"OnToggle{suffix}Change";
                sbListener.AppendLine($"\t\t\t{fieldName}.onValueChanged.RemoveAllListeners();");
                sbListener.AppendLine($"\t\t\t{fieldName}.onValueChanged.AddListener({fn});");
                sbCallbacks.AppendLine($"\t\tprivate void {fn}(bool isOn)\n\t\t{{\n\t\t}}");
            }
            else if (matched.ComponentTypeName == "Slider")
            {
                string suffix = StripKnownPrefix(fieldName, "slider");
                string fn = $"OnSlider{suffix}Change";
                sbListener.AppendLine($"\t\t\t{fieldName}.onValueChanged.RemoveAllListeners();");
                sbListener.AppendLine($"\t\t\t{fieldName}.onValueChanged.AddListener({fn});");
                sbCallbacks.AppendLine($"\t\tprivate void {fn}(float value)\n\t\t{{\n\t\t}}");
            }
        }

        private static string FormatFieldName(string rawName, UIFieldCodeStyle style)
        {
            if (style == UIFieldCodeStyle.UnderscorePrefix)
            {
                if (rawName.StartsWith("m_", StringComparison.Ordinal)) return rawName[1..];
                if (rawName.StartsWith("_", StringComparison.Ordinal)) return rawName;
                return "_" + rawName;
            }
            else
            {
                if (rawName.StartsWith("m_", StringComparison.Ordinal)) return rawName;
                if (rawName.StartsWith("_", StringComparison.Ordinal)) return "m" + rawName;
                return "m_" + rawName;
            }
        }

        private static string StripKnownPrefix(string fieldName, params string[] tokens)
        {
            string s = fieldName;
            if (s.StartsWith("m_", StringComparison.Ordinal)) s = s[2..];
            else if (s.StartsWith("_", StringComparison.Ordinal)) s = s[1..];

            for (int i = 0; i < tokens.Length; i++)
            {
                if (s.StartsWith(tokens[i], StringComparison.OrdinalIgnoreCase))
                {
                    return s[tokens[i].Length..];
                }
            }
            return s;
        }

        private static string GetRelativePath(Transform child, Transform root)
        {
            var stack = new Stack<string>(8);
            var cur = child;
            while (cur != null && cur != root)
            {
                stack.Push(cur.name);
                cur = cur.parent;
            }
            return string.Join("/", stack);
        }
    }
}
