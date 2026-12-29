using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace Launcher
{


    public sealed class GameLoadUpdateUI : LauncherUIBase
    {

		#region 脚本工具生成的代码

		private Slider _sliderPro;
		private Text _textPercent;
		private Text _textTips;
		private RawImage _bgRawImage;

		protected override void ScriptGenerator()
		{
			_sliderPro = FindChildComponent<Slider>("m_sliderPro");
			_textPercent = FindChildComponent<Text>("m_sliderPro/m_textPercent");
			_textTips = FindChildComponent<Text>("m_textTips");
			_bgRawImage = FindChildComponent<RawImage>("Bg");
			ApplyBackgroundAspectFit();
		}

		private void ApplyBackgroundAspectFit()
		{
			if (_bgRawImage == null || _bgRawImage.texture == null)
				return;

			int w = _bgRawImage.texture.width;
			int h = _bgRawImage.texture.height;
			if (w <= 0 || h <= 0)
				return;

			AspectRatioFitter fitter = _bgRawImage.GetComponent<AspectRatioFitter>();
			if (fitter == null)
				fitter = _bgRawImage.gameObject.AddComponent<AspectRatioFitter>();

			fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
			fitter.aspectRatio = (float)w / h;
		}

        #endregion
        public override void OnInit(object param)
        {
            LauncherMgr.OnProgressUpdate -= RefreshUI;
            LauncherMgr.OnProgressUpdate += RefreshUI;
            LauncherMgr.OnCloseLoading -= OnCloseSignal;
            LauncherMgr.OnCloseLoading += OnCloseSignal;

            string initialTips = param as string ?? "正在连接游戏世界...";
            RefreshUI(0f, initialTips);
        }

        public override void Hide()
        {
            LauncherMgr.OnProgressUpdate -= RefreshUI;
            LauncherMgr.OnCloseLoading -= OnCloseSignal;
            base.Hide();
        }

        private void RefreshUI(float progress, string tips)
        {
            float clamped = Mathf.Clamp01(progress);
            if (_sliderPro != null) _sliderPro.value = clamped;
            if (_textPercent != null) _textPercent.text = $"{Mathf.RoundToInt(clamped * 100f)}%";
            if (_textTips != null && !string.IsNullOrEmpty(tips)) _textTips.text = tips;
        }

        private void OnCloseSignal()
        {
            LauncherMgr.OnProgressUpdate -= RefreshUI;
            LauncherMgr.OnCloseLoading -= OnCloseSignal;
        }

        public override GameObject CreateFallbackHierarchy(Transform parent)
        {
            var root = new GameObject("LoadUpdateUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            root.transform.SetParent(parent, false);
            var bg = root.GetComponent<Image>();
            bg.color = new Color(0.09f, 0.11f, 0.15f, 1f);

            Font builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (builtinFont == null) builtinFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            titleGo.transform.SetParent(root.transform, false);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.5f, 0.58f);
            titleRt.anchorMax = new Vector2(0.5f, 0.58f);
            titleRt.sizeDelta = new Vector2(800f, 100f);
            var titleText = titleGo.GetComponent<Text>();
            titleText.font = builtinFont;
            titleText.fontSize = 54;
            titleText.fontStyle = FontStyle.Bold;
            titleText.alignment = TextAnchor.MiddleCenter;
            titleText.color = Color.white;
            titleText.text = Application.productName;

            var sliderGo = new GameObject("m_sliderPro", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(root.transform, false);
            var sliderRt = sliderGo.GetComponent<RectTransform>();
            sliderRt.anchorMin = new Vector2(0.5f, 0.22f);
            sliderRt.anchorMax = new Vector2(0.5f, 0.22f);
            sliderRt.sizeDelta = new Vector2(760f, 32f);

            var sliderBgGo = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            sliderBgGo.transform.SetParent(sliderGo.transform, false);
            var sliderBgRt = sliderBgGo.GetComponent<RectTransform>();
            sliderBgRt.anchorMin = Vector2.zero;
            sliderBgRt.anchorMax = Vector2.one;
            sliderBgRt.offsetMin = Vector2.zero;
            sliderBgRt.offsetMax = Vector2.zero;
            sliderBgGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.16f);

            var fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            var fillAreaRt = fillAreaGo.GetComponent<RectTransform>();
            fillAreaRt.anchorMin = Vector2.zero;
            fillAreaRt.anchorMax = Vector2.one;
            fillAreaRt.offsetMin = Vector2.zero;
            fillAreaRt.offsetMax = Vector2.zero;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            fillGo.GetComponent<Image>().color = new Color(0.24f, 0.72f, 0.96f, 1f);

            var slider = sliderGo.GetComponent<Slider>();
            slider.interactable = false;
            slider.transition = Selectable.Transition.None;
            slider.fillRect = fillRt;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0f;

            var tipsGo = new GameObject("m_textTips", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            tipsGo.transform.SetParent(root.transform, false);
            var tipsRt = tipsGo.GetComponent<RectTransform>();
            tipsRt.anchorMin = new Vector2(0.5f, 0.16f);
            tipsRt.anchorMax = new Vector2(0.5f, 0.16f);
            tipsRt.sizeDelta = new Vector2(800f, 60f);
            var tipsTxt = tipsGo.GetComponent<Text>();
            tipsTxt.font = builtinFont;
            tipsTxt.fontSize = 30;
            tipsTxt.alignment = TextAnchor.MiddleCenter;
            tipsTxt.color = new Color(0.82f, 0.86f, 0.92f, 1f);
            tipsTxt.text = "正在加载中...";

            return root;
        }

    }











}

