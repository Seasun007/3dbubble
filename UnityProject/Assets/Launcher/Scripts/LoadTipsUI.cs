using System;
using UnityEngine;
using UnityEngine.UI;

namespace Launcher
{
    /// <summary>
    /// 首屏异常重试提示框（兼容预制体或纯代码自动生成兜底）。
    /// </summary>
    public sealed class LoadTipsUI : LauncherUIBase
    {
        private Text _descText;
        private Button _confirmBtn;
        private Button _cancelBtn;

        private Action _onConfirm;
        private Action _onCancel;

        protected override void ScriptGenerator()
        {
            _descText = FindChildComponent<Text>("m_textDesc");
            _confirmBtn = FindChildComponent<Button>("m_btnConfirm");
            _cancelBtn = FindChildComponent<Button>("m_btnCancel");

            if (_confirmBtn != null)
            {
                _confirmBtn.onClick.RemoveAllListeners();
                _confirmBtn.onClick.AddListener(() =>
                {
                    var cb = _onConfirm;
                    Close();
                    cb?.Invoke();
                });
            }

            if (_cancelBtn != null)
            {
                _cancelBtn.onClick.RemoveAllListeners();
                _cancelBtn.onClick.AddListener(() =>
                {
                    var cb = _onCancel;
                    Close();
                    cb?.Invoke();
                });
            }
        }

        public override void OnInit(object param)
        {
            if (_descText != null && param is string msg)
            {
                _descText.text = msg;
            }
        }

        public void SetCallbacks(Action onConfirm, Action onCancel = null)
        {
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            if (_cancelBtn != null) _cancelBtn.gameObject.SetActive(onCancel != null);
        }

        public override GameObject CreateFallbackHierarchy(Transform parent)
        {
            var maskGo = new GameObject("LoadTipsUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            maskGo.transform.SetParent(parent, false);
            maskGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

            var boxGo = new GameObject("Box", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            boxGo.transform.SetParent(maskGo.transform, false);
            var boxRt = boxGo.GetComponent<RectTransform>();
            boxRt.sizeDelta = new Vector2(760f, 420f);
            boxGo.GetComponent<Image>().color = new Color(0.16f, 0.19f, 0.24f, 1f);

            var descGo = new GameObject("m_textDesc", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            descGo.transform.SetParent(boxGo.transform, false);
            var descRt = descGo.GetComponent<RectTransform>();
            descRt.anchoredPosition = new Vector2(0f, 50f);
            descRt.sizeDelta = new Vector2(680f, 220f);
            var txt = descGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = 30;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;

            var btnGo = new GameObject("m_btnConfirm", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(boxGo.transform, false);
            var btnRt = btnGo.GetComponent<RectTransform>();
            btnRt.anchoredPosition = new Vector2(0f, -120f);
            btnRt.sizeDelta = new Vector2(260f, 80f);
            btnGo.GetComponent<Image>().color = new Color(0.24f, 0.68f, 0.94f, 1f);

            var btnTxtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            btnTxtGo.transform.SetParent(btnGo.transform, false);
            var btnTxtRt = btnTxtGo.GetComponent<RectTransform>();
            btnTxtRt.anchorMin = Vector2.zero;
            btnTxtRt.anchorMax = Vector2.one;
            btnTxtRt.offsetMin = Vector2.zero;
            btnTxtRt.offsetMax = Vector2.zero;
            var btnTxt = btnTxtGo.GetComponent<Text>();
            btnTxt.font = font;
            btnTxt.fontSize = 32;
            btnTxt.alignment = TextAnchor.MiddleCenter;
            btnTxt.color = Color.white;
            btnTxt.text = "重 试";

            return maskGo;
        }
    }
}
