using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using UnityEngine.SceneManagement;
using Cysharp.Threading.Tasks;
using HexBubble;
using Launcher;

namespace GameLogic
{
	[Window(UILayer.UI, location: "GameMainUI")]
	public class GameMainUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textInfo;
		private Button _btnOpenGame;
		private Button _btnSettings;
		private Button _btnxiaochenxu;
		private Button _btnfengxing;
		private Button _btnqiandao;
		private Button _btnTiadd;
		private UIStaminaView _staminaView;
		private RectTransform _rectStamina;
		private RectTransform _rectSettings;
		private RectTransform _rectGameClub;
		private float _baseStaminaY;
		private float _baseSettingsY;
		private float _baseGameClubY;
		private bool _hasCachedTopSafeBase;
		private bool _isStartingGame;
#if UNITY_WEIXIN && !UNITY_EDITOR
		private WeChatGameClubDriver _gameClubDriver;
#endif

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textInfo = FindChildComponent<Text>("m_rectContent/m_textInfo");
			_btnOpenGame = FindChildComponent<Button>("m_rectContent/m_btnOpenGame");
			_btnSettings = FindChildComponent<Button>("m_btnSettings");
			_btnxiaochenxu = FindChildComponent<Button>("Xiaochenxu/m_btnxiaochenxu");
			_btnfengxing = FindChildComponent<Button>("Fengxiang/m_btnfengxing");
			_btnqiandao = FindChildComponent<Button>("qiandao/m_btnqiandao");
			_btnTiadd = FindChildComponent<Button>("Tl/m_btnTiadd");
			_staminaView = FindChildComponent<UIStaminaView>("Tl");
			_rectStamina = FindChildComponent<RectTransform>("Tl");
			_rectSettings = FindChildComponent<RectTransform>("m_btnSettings");
			_rectGameClub = FindChildComponent<RectTransform>("m_rectGameClub");
			if (!_hasCachedTopSafeBase)
			{
				_hasCachedTopSafeBase = true;
				if (_rectStamina != null) _baseStaminaY = _rectStamina.anchoredPosition.y;
				if (_rectSettings != null) _baseSettingsY = _rectSettings.anchoredPosition.y;
				if (_rectGameClub != null) _baseGameClubY = _rectGameClub.anchoredPosition.y;
			}
			_btnOpenGame.onClick.RemoveAllListeners();
			_btnOpenGame.onClick.AddListener(OnClickOpenGameBtn);
			_btnSettings.onClick.RemoveAllListeners();
			_btnSettings.onClick.AddListener(OnClickSettingsBtn);
			_btnxiaochenxu.onClick.RemoveAllListeners();
			_btnxiaochenxu.onClick.AddListener(OnClickxiaochenxuBtn);
			_btnfengxing.onClick.RemoveAllListeners();
			_btnfengxing.onClick.AddListener(OnClickfengxingBtn);
			_btnqiandao.onClick.RemoveAllListeners();
			_btnqiandao.onClick.AddListener(OnClickqiandaoBtn);
			if (_btnTiadd != null)
			{
				_btnTiadd.onClick.RemoveAllListeners();
				_btnTiadd.onClick.AddListener(OnClickTiaddBtn);
			}
		}

		#endregion

		#region 关卡显示同步

		protected override void RegisterEvent()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			LevelManager.LevelChanged += OnLevelChanged;
		}

		protected override void OnCreate()
		{
			BubbleGameFlow.IsInMainMenu = true;
			_isStartingGame = false;
			ApplyMainMenuSafeArea();
			GameAudioManager.StopAllSfx();
			GameAudioManager.PlayMainMenuBgm();
			RefreshLevelText();
			_staminaView?.RefreshDisplay();
			EnsureWeChatGameClubVisible();
		}

		protected override void OnRefresh()
		{
			BubbleGameFlow.IsInMainMenu = true;
			_isStartingGame = false;
			ApplyMainMenuSafeArea();
			GameAudioManager.StopAllSfx();
			GameAudioManager.PlayMainMenuBgm();
			RefreshLevelText();
			_staminaView?.RefreshDisplay();
			EnsureWeChatGameClubVisible();
		}

		private void ApplyMainMenuSafeArea()
		{
			// 避让刘海屏与微信右上角胶囊（背景 RawImage 不受影响，仍铺满全屏无黑边）
			ApplySafeArea(_rectContent);
			float topInset = _rectContent != null ? Mathf.Max(0f, -_rectContent.offsetMax.y) : 0f;

			if (_rectStamina != null)
			{
				Vector2 p = _rectStamina.anchoredPosition;
				p.y = _baseStaminaY - topInset;
				_rectStamina.anchoredPosition = p;
			}

			if (_rectSettings != null)
			{
				Vector2 p = _rectSettings.anchoredPosition;
				p.y = _baseSettingsY - topInset;
				_rectSettings.anchoredPosition = p;
			}

			if (_rectGameClub != null)
			{
				Vector2 p = _rectGameClub.anchoredPosition;
				p.y = _baseGameClubY - topInset;
				_rectGameClub.anchoredPosition = p;
			}
		}

		protected override void OnDestroy()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			BubbleGameFlow.IsInMainMenu = false;
			HideWeChatGameClub(destroy: true);
		}

		private void EnsureWeChatGameClubVisible()
		{
#if UNITY_WEIXIN && !UNITY_EDITOR
			if (gameObject == null)
				return;
			if (_gameClubDriver == null)
			{
				_gameClubDriver = gameObject.GetComponent<WeChatGameClubDriver>();
				if (_gameClubDriver == null)
					_gameClubDriver = gameObject.AddComponent<WeChatGameClubDriver>();
			}
			_gameClubDriver.EnsureCreatedAndSync(_rectGameClub);
#endif
		}

		private void HideWeChatGameClub(bool destroy = false)
		{
#if UNITY_WEIXIN && !UNITY_EDITOR
			if (_gameClubDriver != null)
			{
				if (destroy)
					_gameClubDriver.DisposeButton();
				else
					_gameClubDriver.ForceHide();
			}
#endif
		}

		private void OnLevelChanged(int levelNumber)
		{
			if (_textInfo != null)
				_textInfo.text = FormatMainMenuLevelTitle(levelNumber);
		}

		private void RefreshLevelText()
		{
			if (_textInfo != null)
				_textInfo.text = FormatMainMenuLevelTitle(LevelManager.GetActiveLevelNumber());
		}

		private static string FormatMainMenuLevelTitle(int levelNumber)
		{
			int safeLevel = Mathf.Max(1, levelNumber);
			return $"第  <size=92><color=#FFF066>{safeLevel}</color></size>  关";
		}

		#endregion

		#region 事件回调

		private void OnClickOpenGameBtn()
		{
			if (_isStartingGame || (_staminaView != null && _staminaView.IsAnimatingConsume))
				return;

			// 扣除 1 点体力，不足则播放抖动提示并拦截进入（不再提前找 LevelManager）
			if (!StaminaSystem.TryConsume(StaminaSystem.CostPerGame))
			{
				GameAudioManager.PlayError();
				_staminaView?.PlayInsufficientFeedback();
				return;
			}

			GameAudioManager.PlayButtonClick();
			StartGameWithStaminaAnimAsync().Forget();
		}

		private async UniTaskVoid StartGameWithStaminaAnimAsync()
		{
			_isStartingGame = true;
			HideWeChatGameClub();
			try
			{
				if (_staminaView != null && _btnOpenGame != null)
				{
					await _staminaView.PlayConsumeAnimationAsync(_btnOpenGame.transform as RectTransform);
				}

				await LoadingTransitionAnimator.RunTransitionAsync(async () =>
				{
					// 1. 先异步叠加加载 GameScene（加载完，LevelManager 才会出现在场景里）
					await GameApp.EnterGameAsync();

					// 2. 场景加载完成后，再获取 LevelManager 并准备关卡
					LevelManager levelManager = UnityEngine.Object.FindObjectOfType<LevelManager>();
					if (levelManager == null)
					{
						Debug.LogError("GameScene 加载完成，但仍找不到 LevelManager！");
						return;
					}

					levelManager.EnsureCurrentLevelReadyForPlay();
					BubbleGameFlow.IsInMainMenu = false;
					Time.timeScale = 1f;

					// 3. 打开游戏过程 UI
					await GameModule.UI.ShowUIAsyncAwait<GamePlayUI>();

					// 4. 关闭主菜单
					Close();
				}, "正在进入关卡...");
			}
			finally
			{
				_isStartingGame = false;
			}
		}

		private void OnClickSettingsBtn()
		{
			HideWeChatGameClub();
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<SettingsGameUI>();
		}

		private void OnClickxiaochenxuBtn()
		{
			HideWeChatGameClub();
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<XiaochenxuGameUI>();
		}

		private void OnClickfengxingBtn()
		{
			HideWeChatGameClub();
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<ShareGameUI>();
		}

		private void OnClickqiandaoBtn()
		{
			HideWeChatGameClub();
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<SignInGameUI>();
		}

		private void OnClickTiaddBtn()
		{
			HideWeChatGameClub();
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<StaminaAddUI>();
		}

		#endregion
	}

#if UNITY_WEIXIN && !UNITY_EDITOR
	/// <summary>
	/// 微信内置「游戏圈」透明原生热区控制器：
	///   · 自动读取 UGUI 图标节点 m_rectGameClub 的屏幕矩形并换算成微信逻辑像素坐标，盖上全透明点击热区；
	///   · 任意主页弹窗打开、进入关卡或过场动画时自动隐藏，回到干净主页后自动恢复显示。
	/// </summary>
	public sealed class WeChatGameClubDriver : MonoBehaviour
	{
		private WeChatWASM.WXGameClubButton _button;
		private RectTransform _targetRect;
		private bool _isShown;
		private float _checkTimer;
		private readonly Vector3[] _corners = new Vector3[4];

		public void EnsureCreatedAndSync(RectTransform targetRect)
		{
			_targetRect = targetRect;

			if (_button == null)
			{
				try
				{
					Canvas.ForceUpdateCanvases();
					GetWeChatRect(_targetRect, out int left, out int top, out int width, out int height);

					_button = WeChatWASM.WX.CreateGameClubButton(new WeChatWASM.WXCreateGameClubButtonParam
					{
						type = WeChatWASM.GameClubButtonType.text,
						text = string.Empty,
						hasRedDot = false,
						style = new WeChatWASM.GameClubButtonStyle
						{
							left = left,
							top = top,
							width = width,
							height = height,
							backgroundColor = string.Empty,
							borderColor = string.Empty,
							borderWidth = 0
						}
					});
					_isShown = true;
				}
				catch (System.Exception ex)
				{
					Debug.LogWarning($"[WeChatGameClub] 创建游戏圈透明热区失败: {ex.Message}");
				}
			}

			SyncVisibility();
		}

		private void GetWeChatRect(RectTransform rt, out int left, out int top, out int width, out int height)
		{
			int winW = 375;
			int winH = 812;
			int safeTop = 44;
			var winInfo = WeChatWASM.WX.GetWindowInfo();
			if (winInfo != null)
			{
				if (winInfo.windowWidth > 0) winW = (int)winInfo.windowWidth;
				if (winInfo.windowHeight > 0) winH = (int)winInfo.windowHeight;
				if (winInfo.safeArea != null) safeTop = Mathf.Max(20, (int)winInfo.safeArea.top);
			}

			if (rt != null && Screen.width > 0 && Screen.height > 0)
			{
				rt.GetWorldCorners(_corners);
				Canvas rootCanvas = rt.GetComponentInParent<Canvas>();
				Camera cam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
					? rootCanvas.worldCamera
					: null;

				Vector2 minScreen = new Vector2(float.MaxValue, float.MaxValue);
				Vector2 maxScreen = new Vector2(float.MinValue, float.MinValue);
				for (int i = 0; i < 4; i++)
				{
					Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, _corners[i]);
					if (sp.x < minScreen.x) minScreen.x = sp.x;
					if (sp.y < minScreen.y) minScreen.y = sp.y;
					if (sp.x > maxScreen.x) maxScreen.x = sp.x;
					if (sp.y > maxScreen.y) maxScreen.y = sp.y;
				}

				float scaleX = (float)winW / Screen.width;
				float scaleY = (float)winH / Screen.height;

				left = Mathf.RoundToInt(minScreen.x * scaleX);
				// Unity 屏幕 Y 从下往上，微信逻辑坐标 Y 从上往下
				top = Mathf.RoundToInt((Screen.height - maxScreen.y) * scaleY);
				width = Mathf.Max(36, Mathf.RoundToInt((maxScreen.x - minScreen.x) * scaleX));
				height = Mathf.Max(36, Mathf.RoundToInt((maxScreen.y - minScreen.y) * scaleY));
				return;
			}

			left = 18;
			top = safeTop + 152;
			width = 52;
			height = 52;
		}

		public void ForceHide()
		{
			if (_button != null && _isShown)
			{
				_button.Hide();
				_isShown = false;
			}
		}

		public void DisposeButton()
		{
			if (_button != null)
			{
				_button.Hide();
				_button.Destroy();
				_button = null;
				_isShown = false;
			}
		}

		private void Update()
		{
			if (_button == null)
				return;

			_checkTimer += Time.unscaledDeltaTime;
			if (_checkTimer < 0.15f)
				return;
			_checkTimer = 0f;

			SyncVisibility();
		}

		private void OnDisable()
		{
			ForceHide();
		}

		private void OnDestroy()
		{
			DisposeButton();
		}

		private void SyncVisibility()
		{
			if (_button == null)
				return;

			bool shouldShow =
				BubbleGameFlow.IsInMainMenu &&
				!LoadingTransitionAnimator.IsTransitioning &&
				!IsAnyMainMenuPopupOpen();

			if (shouldShow && !_isShown)
			{
				_button.Show();
				_isShown = true;
			}
			else if (!shouldShow && _isShown)
			{
				_button.Hide();
				_isShown = false;
			}
		}

		private static bool IsAnyMainMenuPopupOpen()
		{
			return IsWindowVisible<SettingsGameUI>()
				|| IsWindowVisible<XiaochenxuGameUI>()
				|| IsWindowVisible<ShareGameUI>()
				|| IsWindowVisible<SignInGameUI>()
				|| IsWindowVisible<StaminaAddUI>();
		}

		private static bool IsWindowVisible<T>() where T : UIWindow
		{
			T win = GameModule.UI.GetWindow<T>();
			return win != null && win.Visible;
		}
	}
#endif
}