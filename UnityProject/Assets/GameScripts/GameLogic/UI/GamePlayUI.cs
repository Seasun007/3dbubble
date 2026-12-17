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
		private GameObject _goRainbowLock;
		private Button _btnHoming;
		private Image _imgHomingActive;
		private GameObject _goHomingCount;
		private Text _textHomingCount;
		private GameObject _goHomingAd;
		private GameObject _goHomingLock;
		private Button _btnDye;
		private Image _imgDyeActive;
		private GameObject _goDyeCount;
		private Text _textDyeCount;
		private GameObject _goDyeAd;
		private GameObject _goDyeLock;
		private GameObject _goPropToast;
		private Text _textPropToast;
		private GameObject _goTutorialGuide;
		private Text _textTutorialTip;
		private RectTransform _rectTutorialPaw;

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
			_goRainbowLock = FindChild("m_rectContent/m_rectPropBar/m_btnRainbow/m_goRainbowLock").gameObject;
			_btnHoming = FindChildComponent<Button>("m_rectContent/m_rectPropBar/m_btnHoming");
			_imgHomingActive = FindChildComponent<Image>("m_rectContent/m_rectPropBar/m_btnHoming/m_imgHomingActive");
			_goHomingCount = FindChild("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingCount").gameObject;
			_textHomingCount = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingCount/m_textHomingCount");
			_goHomingAd = FindChild("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingAd").gameObject;
			_goHomingLock = FindChild("m_rectContent/m_rectPropBar/m_btnHoming/m_goHomingLock").gameObject;
			_btnDye = FindChildComponent<Button>("m_rectContent/m_rectPropBar/m_btnDye");
			_imgDyeActive = FindChildComponent<Image>("m_rectContent/m_rectPropBar/m_btnDye/m_imgDyeActive");
			_goDyeCount = FindChild("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeCount").gameObject;
			_textDyeCount = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeCount/m_textDyeCount");
			_goDyeAd = FindChild("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeAd").gameObject;
			_goDyeLock = FindChild("m_rectContent/m_rectPropBar/m_btnDye/m_goDyeLock").gameObject;
			_goPropToast = FindChild("m_rectContent/m_rectPropBar/m_goPropToast").gameObject;
			_textPropToast = FindChildComponent<Text>("m_rectContent/m_rectPropBar/m_goPropToast/m_textPropToast");
			_goTutorialGuide = FindChild("m_rectContent/m_goTutorialGuide").gameObject;
			_textTutorialTip = FindChildComponent<Text>("m_rectContent/m_goTutorialGuide/TipCard/m_textTutorialTip");
			_rectTutorialPaw = FindChildComponent<RectTransform>("m_rectContent/m_goTutorialGuide/m_rectTutorialPaw");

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
		private BubbleGameFlow _flow;
		private float _toastTimer;
		private bool _lowAmmoHintShownThisLevel;
		private int _tutorialStep; // 0=无, 1=拖动瞄准发射, 2=点击切换颜色
		private int _tutorialStep2Shots;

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
			_lowAmmoHintShownThisLevel = false;
			ApplySafeArea(_rectContent);
			GameAudioManager.PlayGameplayBgm();
			EnsureLevelTextOutline();
			RefreshLevelText();

			if (_goPropToast != null)
				_goPropToast.SetActive(false);

			BindLauncherIfNeeded();
			RefreshAllPropSlots();
			EvaluateTutorialOrFeatureUnlock(LevelManager.GetActiveLevelNumber());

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
			_lowAmmoHintShownThisLevel = false;
			ApplySafeArea(_rectContent);
			GameAudioManager.PlayGameplayBgm();
			RefreshLevelText();
			BindLauncherIfNeeded();
			RefreshAllPropSlots();
			EvaluateTutorialOrFeatureUnlock(LevelManager.GetActiveLevelNumber());
		}

		protected override void OnDestroy()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			PropSystem.PropCountChanged -= OnPropCountChanged;
			PropSystem.PropRefunded -= OnPropRefunded;

			if (_launcher != null)
			{
				_launcher.ActivePropChanged -= OnActivePropChanged;
				_launcher.ShotFired -= OnLauncherShotFired;
				_launcher.QueueSwapped -= OnLauncherQueueSwapped;
				_launcher = null;
			}
		}

		private void OnLevelChanged(int levelNumber)
		{
			_lowAmmoHintShownThisLevel = false;
			if (_textLevel != null)
				_textLevel.text = LevelManager.FormatLevelTitle(levelNumber);

			EvaluateTutorialOrFeatureUnlock(levelNumber);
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
				_launcher.ShotFired -= OnLauncherShotFired;
				_launcher.ShotFired += OnLauncherShotFired;
				_launcher.QueueSwapped -= OnLauncherQueueSwapped;
				_launcher.QueueSwapped += OnLauncherQueueSwapped;
			}
		}

		private void EvaluateTutorialOrFeatureUnlock(int levelNumber)
		{
			if (levelNumber == 1)
			{
				SetTutorialStep(1);
				return;
			}

			SetTutorialStep(0);
			NewFeatureUnlockUI.TryShowForLevel(levelNumber);
			ObstacleIntroUI.TryShowForLevel(levelNumber);
		}

		private void SetTutorialStep(int step)
		{
			_tutorialStep = step;
			if (step == 2)
				_tutorialStep2Shots = 0;

			if (_goTutorialGuide != null)
				_goTutorialGuide.SetActive(step > 0);

			if (_textTutorialTip != null)
			{
				if (step == 1)
					_textTutorialTip.text = "按住屏幕拖动瞄准，松手发射消除同色球！";
				else if (step == 2)
					_textTutorialTip.text = "点击发射球或备选球，可随时切换颜色！";
			}
		}

		private void CompleteTutorial(string praiseToast = null)
		{
			SetTutorialStep(0);

			if (!string.IsNullOrEmpty(praiseToast))
				ShowPropToast(praiseToast, 2.8f);
		}

		private void OnLauncherShotFired()
		{
			if (_tutorialStep == 1)
			{
				SetTutorialStep(2);
			}
			else if (_tutorialStep == 2)
			{
				_tutorialStep2Shots++;
				if (_tutorialStep2Shots >= 2)
					CompleteTutorial("打断上方支撑，悬空球会一起滚落清空！");
			}
		}

		private void OnLauncherQueueSwapped()
		{
			if (_tutorialStep == 2)
				CompleteTutorial("太棒了！打断上方支撑，悬空球会一起滚落清空！");
		}

		private void TickPropUi(float unscaledDeltaTime)
		{
			if (_launcher == null)
				BindLauncherIfNeeded();

			if (_flow == null)
				_flow = UnityEngine.Object.FindObjectOfType<BubbleGameFlow>();

			PropType activeProp = _launcher != null ? _launcher.ActiveProp : PropType.None;
			PropType recommendedProp = ResolveLowAmmoRecommendedProp(activeProp);

			UpdateSlotPulse(_btnRainbow, activeProp == PropType.Rainbow || recommendedProp == PropType.Rainbow);
			UpdateSlotPulse(_btnHoming, activeProp == PropType.Homing || recommendedProp == PropType.Homing);
			UpdateSlotPulse(_btnDye, activeProp == PropType.Dye || recommendedProp == PropType.Dye);

			if (recommendedProp != PropType.None && !_lowAmmoHintShownThisLevel)
			{
				_lowAmmoHintShownThisLevel = true;
				ShowPropToast($"弹药紧张！试试【{PropSystem.GetDisplayName(recommendedProp)}】快速破局", 2.6f);
			}

			if (_toastTimer > 0f)
			{
				_toastTimer -= unscaledDeltaTime;
				if (_toastTimer <= 0f && _goPropToast != null)
					_goPropToast.SetActive(false);
			}

			UpdateTutorialPawAnimation();
		}

		private PropType ResolveLowAmmoRecommendedProp(PropType activeProp)
		{
			if (activeProp != PropType.None || _launcher == null || _flow == null)
				return PropType.None;

			if (_flow.State != BubbleGameState.Playing || _launcher.RemainingShots > 8 || _launcher.RemainingShots <= 0)
				return PropType.None;

			// 残局球少优先推荐追踪球精准收尾；中盘球多优先推荐染色球清大片；否则推荐彩虹球
			if (_flow.RemainingBalls <= 40 && PropSystem.IsUnlocked(PropType.Homing))
				return PropType.Homing;
			if (PropSystem.IsUnlocked(PropType.Dye))
				return PropType.Dye;
			if (PropSystem.IsUnlocked(PropType.Homing))
				return PropType.Homing;
			if (PropSystem.IsUnlocked(PropType.Rainbow))
				return PropType.Rainbow;

			return PropType.None;
		}

		private void UpdateTutorialPawAnimation()
		{
			if (_tutorialStep <= 0 || _rectTutorialPaw == null)
				return;

			float t = Time.unscaledTime;
			if (_tutorialStep == 1)
			{
				// 第 1 步：熊爪在球场中下部做左右滑动瞄准示范
				float x = Mathf.Sin(t * 2.4f) * 210f;
				float y = -140f + Mathf.Abs(Mathf.Cos(t * 2.4f)) * 45f;
				_rectTutorialPaw.anchoredPosition = new Vector2(x, y);
				_rectTutorialPaw.localRotation = Quaternion.Euler(0f, 0f, -x * 0.06f);
				_rectTutorialPaw.localScale = Vector3.one;
			}
			else if (_tutorialStep == 2)
			{
				// 第 2 步：熊爪指向底部发射球区域做上下轻点示范
				float tap = Mathf.Abs(Mathf.Sin(t * 4.5f));
				_rectTutorialPaw.anchoredPosition = new Vector2(68f, -520f + tap * 26f);
				_rectTutorialPaw.localRotation = Quaternion.Euler(0f, 0f, 16f);
				float s = Mathf.Lerp(0.92f, 1.04f, tap);
				_rectTutorialPaw.localScale = new Vector3(s, s, 1f);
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

			RefreshSinglePropSlot(PropType.Rainbow, activeProp, _btnRainbow, _imgRainbowActive, _goRainbowCount, _textRainbowCount, _goRainbowAd, _goRainbowLock);
			RefreshSinglePropSlot(PropType.Homing, activeProp, _btnHoming, _imgHomingActive, _goHomingCount, _textHomingCount, _goHomingAd, _goHomingLock);
			RefreshSinglePropSlot(PropType.Dye, activeProp, _btnDye, _imgDyeActive, _goDyeCount, _textDyeCount, _goDyeAd, _goDyeLock);
		}

		private static void RefreshSinglePropSlot(
			PropType propType,
			PropType activeProp,
			Button slotButton,
			Image activeHighlight,
			GameObject countBadge,
			Text countText,
			GameObject adBadge,
			GameObject lockBadge)
		{
			bool unlocked = PropSystem.IsUnlocked(propType);

			if (slotButton != null && slotButton.targetGraphic != null)
				slotButton.targetGraphic.color = unlocked ? Color.white : new Color(0.58f, 0.58f, 0.58f, 1f);

			if (lockBadge != null)
				lockBadge.SetActive(!unlocked);

			if (!unlocked)
			{
				if (countBadge != null) countBadge.SetActive(false);
				if (adBadge != null) adBadge.SetActive(false);
				if (activeHighlight != null) activeHighlight.gameObject.SetActive(false);
				return;
			}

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

			// 未解锁道具：点击仅提示解锁关卡，不激活也不弹广告
			if (!PropSystem.IsUnlocked(propType))
			{
				GameAudioManager.PlayError();
				ShowPropToast($"第 {PropSystem.GetUnlockLevel(propType)} 关解锁【{PropSystem.GetDisplayName(propType)}】！");
				return;
			}

			BindLauncherIfNeeded();

			// 再次点击已激活的道具：取消选择并返还次数（放在 count <= 0 判断前，防止最后一颗取消时误弹广告窗）
			if (_launcher != null && _launcher.ActiveProp == propType)
			{
				GameAudioManager.PlayPopupClose();
				_launcher.ClearActiveProp(refundIfArmed: true);
				ShowPropToast($"已取消【{PropSystem.GetDisplayName(propType)}】，次数已返还");
				return;
			}

			int count = PropSystem.GetCount(propType);
			if (count <= 0)
			{
				GameAudioManager.PlayButtonClick();
				GameModule.UI.ShowUIAsync<PropAdConfirmUI>(propType);
				return;
			}

			if (_launcher == null)
			{
				GameAudioManager.PlayError();
				ShowPropToast("发射器未就绪，请稍后再试");
				return;
			}

			if (!_launcher.CanShoot)
			{
				GameAudioManager.PlayError();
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
			GameAudioManager.PlayButtonClick();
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
					if (_textBalls != null) _textBalls.text = "--";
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
					_textBalls.text = $"{balls}";
			}
		}
	}
}
