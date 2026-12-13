using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	[Window(UILayer.UI, location: "GamePlayUI")]
	public class GamePlayUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnHomes;
		private Text _textScore;
		private Text _textBalls;
		private Text _textLevel;
		private RectTransform _rectPropBar;
		private Button _btnRainbow;
		private Image _imgRainbowActive;
		private GameObject _goRainbowCount;
		private Text _textRainbowCount;
		private GameObject _goRainbowAd;
		private Button _btnHoming;
		private Image _imgHomingActive;
		private GameObject _goHomingCount;
		private Text _textHomingCount;
		private GameObject _goHomingAd;
		private Button _btnDye;
		private Image _imgDyeActive;
		private GameObject _goDyeCount;
		private Text _textDyeCount;
		private GameObject _goDyeAd;
		private GameObject _goPropToast;
		private Text _textPropToast;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_btnHomes = FindChildComponent<Button>("m_rectContent/m_btnHomes");
			_textScore = FindChildComponent<Text>("m_rectContent/m_textScore");
			_textBalls = FindChildComponent<Text>("m_rectContent/m_textBalls");
			_textLevel = FindChildComponent<Text>("m_rectContent/m_textLevel");
			_rectPropBar = FindChildComponent<RectTransform>("m_rectContent/m_rectPropBar");
			_btnRainbow = FindChildComponent<Button>("m_rectContent/m_rectPropBar/m_btnRainbow");
			_imgRainbowActive = FindChildComponent<Image>("m_rectContent/m_rectPropBar/m_btnRainbow/m_imgRainbowActive");
			_goRainbowCount = FindChild("m_rectContent/m_rectPropBar/m_btnRainbow/m_goRainbowCount").gameObject;
			_textRainbowCount = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_btnRainbow/m_goRainbowCount/m_textRainbowCount");
			_goRainbowAd = FindChild("m_rectContent/m_rectPropBar/m_btnRainbow/m_goRainbowAd").gameObject;
			_btnHoming = FindChildComponent<Button>("m_rectContent/m_rectPropBar/m_btnHoming");
			_imgHomingActive = FindChildComponent<Image>("m_rectContent/m_rectPropBar/m_btnHoming/m_imgHomingActive");
			_goHomingCount = FindChild("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingCount").gameObject;
			_textHomingCount = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingCount/m_textHomingCount");
			_goHomingAd = FindChild("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingAd").gameObject;
			_btnDye = FindChildComponent<Button>("m_rectContent/m_rectPropBar/m_btnDye");
			_imgDyeActive = FindChildComponent<Image>("m_rectContent/m_rectPropBar/m_btnDye/m_imgDyeActive");
			_goDyeCount = FindChild("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeCount").gameObject;
			_textDyeCount = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeCount/m_textDyeCount");
			_goDyeAd = FindChild("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeAd").gameObject;
			_goPropToast = FindChild("m_rectContent/m_rectPropBar/m_goPropToast").gameObject;
			_textPropToast = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_goPropToast/m_textPropToast");

			_btnHomes.onClick.RemoveAllListeners();
			_btnHomes.onClick.AddListener(OnClickHomesBtn);
			_btnRainbow.onClick.RemoveAllListeners();
			_btnRainbow.onClick.AddListener(OnClickRainbowBtn);
			_btnHoming.onClick.RemoveAllListeners();
			_btnHoming.onClick.AddListener(OnClickHomingBtn);
			_btnDye.onClick.RemoveAllListeners();
			_btnDye.onClick.AddListener(OnClickDyeBtn);
		}

		#endregion

		#region 局内数值与道具显示

		private HudTextDriver _hudDriver;
		private BallLauncher _launcher;
		private float _toastTimer;

		protected override void RegisterEvent()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			LevelManager.LevelChanged += OnLevelChanged;

			PropSystem.PropCountChanged -= OnPropCountChanged;
			PropSystem.PropCountChanged += OnPropCountChanged;

			PropSystem.PropRefunded -= OnPropRefunded;
			PropSystem.PropRefunded += OnPropRefunded;
		}

		protected override void OnCreate()
		{
			BubbleGameFlow.IsInMainMenu = false;
			EnsureLevelTextOutline();
			RefreshLevelText();

			if (_goPropToast != null)
				_goPropToast.SetActive(false);

			BindLauncherIfNeeded();
			RefreshAllPropSlots();

			if (gameObject == null)
				return;

			_hudDriver = gameObject.GetComponent<HudTextDriver>();
			if (_hudDriver == null)
				_hudDriver = gameObject.AddComponent<HudTextDriver>();

			_hudDriver.Bind(_textTitle, _textScore, _textBalls, TickPropUi);
		}

		private void EnsureLevelTextOutline()
		{
			ApplyTextOutline(_textLevel);
			ApplyTextOutline(_textScore);
			ApplyTextOutline(_textBalls);
		}

		private static void ApplyTextOutline(Text target)
		{
			if (target == null)
				return;

			Outline outline = target.GetComponent<Outline>();
			if (outline == null)
				outline = target.gameObject.AddComponent<Outline>();

			outline.effectColor = new Color(0.20f, 0.10f, 0.02f, 0.85f);
			outline.effectDistance = new Vector2(2f, -2f);
		}

		protected override void OnRefresh()
		{
			BubbleGameFlow.IsInMainMenu = false;
			RefreshLevelText();
			BindLauncherIfNeeded();
			RefreshAllPropSlots();
		}

		protected override void OnDestroy()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			PropSystem.PropCountChanged -= OnPropCountChanged;
			PropSystem.PropRefunded -= OnPropRefunded;

			if (_launcher != null)
			{
				_launcher.ActivePropChanged -= OnActivePropChanged;
				_launcher = null;
			}
		}

		private void OnLevelChanged(int levelNumber)
		{
			if (_textLevel != null)
				_textLevel.text = LevelManager.FormatLevelTitle(levelNumber);
		}

		private void RefreshLevelText()
		{
			if (_textLevel != null)
				_textLevel.text = LevelManager.FormatLevelTitle(LevelManager.GetActiveLevelNumber());
		}

		private void BindLauncherIfNeeded()
		{
			if (_launcher != null)
				return;

			_launcher = UnityEngine.Object.FindObjectOfType<BallLauncher>();
			if (_launcher != null)
			{
				_launcher.ActivePropChanged -= OnActivePropChanged;
				_launcher.ActivePropChanged += OnActivePropChanged;
			}
		}

		private void TickPropUi(float unscaledDeltaTime)
		{
			if (_launcher == null)
				BindLauncherIfNeeded();

			PropType activeProp = _launcher != null ? _launcher.ActiveProp : PropType.None;
			UpdateSlotPulse(_btnRainbow, activeProp == PropType.Rainbow);
			UpdateSlotPulse(_btnHoming, activeProp == PropType.Homing);
			UpdateSlotPulse(_btnDye, activeProp == PropType.Dye);

			if (_toastTimer > 0f)
			{
				_toastTimer -= unscaledDeltaTime;
				if (_toastTimer <= 0f && _goPropToast != null)
					_goPropToast.SetActive(false);
			}
		}

		private static void UpdateSlotPulse(Button btn, bool isActive)
		{
			if (btn == null)
				return;

			Transform tr = btn.transform;
			if (isActive)
			{
				float s = 1.05f + 0.04f * Mathf.Sin(Time.unscaledTime * 7.5f);
				tr.localScale = new Vector3(s, s, 1f);
			}
			else if (tr.localScale != Vector3.one)
			{
				tr.localScale = Vector3.one;
			}
		}

		private void RefreshAllPropSlots()
		{
			BindLauncherIfNeeded();
			PropType activeProp = _launcher != null ? _launcher.ActiveProp : PropType.None;

			RefreshSinglePropSlot(PropType.Rainbow, activeProp, _imgRainbowActive, _goRainbowCount, _textRainbowCount, _goRainbowAd);
			RefreshSinglePropSlot(PropType.Homing, activeProp, _imgHomingActive, _goHomingCount, _textHomingCount, _goHomingAd);
			RefreshSinglePropSlot(PropType.Dye, activeProp, _imgDyeActive, _goDyeCount, _textDyeCount, _goDyeAd);
		}

		private static void RefreshSinglePropSlot(
			PropType propType,
			PropType activeProp,
			Image activeHighlight,
			GameObject countBadge,
			Text countText,
			GameObject adBadge)
		{
			int count = PropSystem.GetCount(propType);
			bool hasCount = count > 0;

			if (countBadge != null)
				countBadge.SetActive(hasCount);

			if (countText != null && hasCount)
				countText.text = count.ToString();

			if (adBadge != null)
				adBadge.SetActive(!hasCount);

			if (activeHighlight != null)
				activeHighlight.gameObject.SetActive(activeProp != PropType.None && activeProp == propType);
		}

		private void HandlePropButtonClick(PropType propType)
		{
			if (Time.timeScale <= 0f)
				return;

			BindLauncherIfNeeded();

			// 再次点击已激活的道具：取消选择并返还次数（放在 count <= 0 判断前，防止最后一颗取消时误弹广告窗）
			if (_launcher != null && _launcher.ActiveProp == propType)
			{
				_launcher.ClearActiveProp(refundIfArmed: true);
				ShowPropToast($"已取消【{PropSystem.GetDisplayName(propType)}】，次数已返还");
				return;
			}

			int count = PropSystem.GetCount(propType);
			if (count <= 0)
			{
				GameModule.UI.ShowUIAsync<PropAdConfirmUI>(propType);
				return;
			}

			if (_launcher == null)
			{
				ShowPropToast("发射器未就绪，请稍后再试");
				return;
			}

			if (!_launcher.CanShoot)
			{
				ShowPropToast("当前正在发射或结算中，请稍候");
				return;
			}

			if (_launcher.TryActivateProp(propType))
			{
				ShowPropToast($"已激活【{PropSystem.GetDisplayName(propType)}】：{PropSystem.GetShortDescription(propType)}");
			}
		}

		private void ShowPropToast(string message, float duration = 2.0f)
		{
			if (_goPropToast == null || _textPropToast == null)
				return;

			_textPropToast.text = message;
			_goPropToast.SetActive(true);
			_toastTimer = Mathf.Max(0.8f, duration);
		}

		private void OnPropCountChanged(PropType type, int newCount)
		{
			RefreshAllPropSlots();
		}

		private void OnPropRefunded(PropType type, string reason)
		{
			if (!string.IsNullOrEmpty(reason))
				ShowPropToast(reason);

			RefreshAllPropSlots();
		}

		private void OnActivePropChanged(PropType activeProp)
		{
			RefreshAllPropSlots();
		}

		#endregion

		#region 事件回调

		private void OnClickHomesBtn()
		{
			Time.timeScale = 0f;
			GameModule.UI.ShowUIAsync<ResourceGameUI>();
		}

		private void OnClickRainbowBtn()
		{
			HandlePropButtonClick(PropType.Rainbow);
		}

		private void OnClickHomingBtn()
		{
			HandlePropButtonClick(PropType.Homing);
		}

		private void OnClickDyeBtn()
		{
			HandlePropButtonClick(PropType.Dye);
		}

		#endregion
	}

	/// <summary>
	/// 把「分数 / 剩余球 / 剩余发射球」实时写到三个 Text 上，并驱动道具栏轻提示与呼吸动画。
	/// </summary>
	public class HudTextDriver : MonoBehaviour
	{
		private Text _textShots;
		private Text _textScore;
		private Text _textBalls;
		private Action<float> _onTick;

		private BallLauncher _launcher;
		private BubbleGameFlow _flow;

		private int _lastShots = int.MinValue;
		private int _lastScore = int.MinValue;
		private int _lastBalls = int.MinValue;

		public void Bind(Text textShots, Text textScore, Text textBalls, Action<float> onTick = null)
		{
			_textShots = textShots;
			_textScore = textScore;
			_textBalls = textBalls;
			_onTick = onTick;

			_lastShots = int.MinValue;
			_lastScore = int.MinValue;
			_lastBalls = int.MinValue;

			Refresh();
		}

		private void Update()
		{
			Refresh();
			_onTick?.Invoke(Time.unscaledDeltaTime);
		}

		private void Refresh()
		{
			RefreshShots();
			RefreshScoreAndBalls();
		}

		private void RefreshShots()
		{
			if (_textShots == null)
				return;

			if (_launcher == null)
				_launcher = FindObjectOfType<BallLauncher>();

			if (_launcher == null)
			{
				if (_lastShots != -1)
				{
					_lastShots = -1;
					_textShots.text = "--";
				}

				return;
			}

			int shots = _launcher.RemainingShots;

			if (shots == _lastShots)
				return;

			_lastShots = shots;
			_textShots.text = $"{shots}";
		}

		private void RefreshScoreAndBalls()
		{
			if (_textScore == null && _textBalls == null)
				return;

			if (_flow == null)
				_flow = FindObjectOfType<BubbleGameFlow>();

			if (_flow == null)
			{
				if (_lastScore != -1)
				{
					_lastScore = -1;
					_lastBalls = -1;

					if (_textScore != null) _textScore.text = "分数 --";
					if (_textBalls != null) _textBalls.text = "剩余球 --";
				}

				return;
			}

			int score = _flow.TotalScore;

			if (score != _lastScore)
			{
				_lastScore = score;

				if (_textScore != null)
					_textScore.text = $"分数 {score}";
			}

			int balls = _flow.RemainingBalls;

			if (balls != _lastBalls)
			{
				_lastBalls = balls;

				if (_textBalls != null)
					_textBalls.text = $"剩余球 {balls}";
			}
		}
	}
}
