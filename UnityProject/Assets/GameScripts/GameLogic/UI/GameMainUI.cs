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
		private Button _btnExitGame;
		private Button _btnSettings;
		private Button _btnxiaochenxu;
		private Button _btnfengxing;
		private Button _btnqiandao;
		private Button _btnTiadd;
		private UIStaminaView _staminaView;
		private RectTransform _rectStamina;
		private RectTransform _rectSettings;
		private float _baseStaminaY;
		private float _baseSettingsY;
		private bool _hasCachedTopSafeBase;
		private bool _isStartingGame;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textInfo = FindChildComponent<Text>("m_rectContent/m_textInfo");
			_btnOpenGame = FindChildComponent<Button>("m_rectContent/m_btnOpenGame");
			_btnExitGame = FindChildComponent<Button>("m_rectContent/m_btnExitGame");
			_btnSettings = FindChildComponent<Button>("m_btnSettings");
			_btnxiaochenxu = FindChildComponent<Button>("Xiaochenxu/m_btnxiaochenxu");
			_btnfengxing = FindChildComponent<Button>("Fengxiang/m_btnfengxing");
			_btnqiandao = FindChildComponent<Button>("qiandao/m_btnqiandao");
			_btnTiadd = FindChildComponent<Button>("Tl/m_btnTiadd");
			_staminaView = FindChildComponent<UIStaminaView>("Tl");
			_rectStamina = FindChildComponent<RectTransform>("Tl");
			_rectSettings = FindChildComponent<RectTransform>("m_btnSettings");
			if (!_hasCachedTopSafeBase)
			{
				_hasCachedTopSafeBase = true;
				if (_rectStamina != null) _baseStaminaY = _rectStamina.anchoredPosition.y;
				if (_rectSettings != null) _baseSettingsY = _rectSettings.anchoredPosition.y;
			}
			_btnOpenGame.onClick.RemoveAllListeners();
			_btnOpenGame.onClick.AddListener(OnClickOpenGameBtn);
			_btnExitGame.onClick.RemoveAllListeners();
			_btnExitGame.onClick.AddListener(OnClickExitGameBtn);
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
		}

		protected override void OnDestroy()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			BubbleGameFlow.IsInMainMenu = false;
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

			// 获取关卡管理器
			LevelManager levelManager =
				UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (levelManager == null)
			{
				Debug.LogError("找不到 LevelManager！");
				return;
			}

			// 扣除 1 点体力，不足则播放抖动提示并拦截进入
			if (!StaminaSystem.TryConsume(StaminaSystem.CostPerGame))
			{
				GameAudioManager.PlayError();
				_staminaView?.PlayInsufficientFeedback();
				return;
			}

			GameAudioManager.PlayButtonClick();
			StartGameWithStaminaAnimAsync(levelManager).Forget();
		}

		private async UniTaskVoid StartGameWithStaminaAnimAsync(LevelManager levelManager)
		{
			_isStartingGame = true;
			try
			{
				if (_staminaView != null && _btnOpenGame != null)
				{
					await _staminaView.PlayConsumeAnimationAsync(_btnOpenGame.transform as RectTransform);
				}

				await LoadingTransitionAnimator.RunTransitionAsync(async () =>
				{
					// 首次进入且关卡未动过时直接开打，避免二次重建全部球阵；中途返回再进则干净重开
					levelManager.EnsureCurrentLevelReadyForPlay();
					BubbleGameFlow.IsInMainMenu = false;
					Time.timeScale = 1f;

					// 打开游戏过程 UI
					await GameModule.UI.ShowUIAsyncAwait<GamePlayUI>();

					// 关闭主菜单
					Close();
				}, "正在进入关卡...");
			}
			finally
			{
				_isStartingGame = false;
			}
		}
		private void OnClickExitGameBtn()
		{
			GameAudioManager.PlayButtonClick();
			Application.Quit();
		}
		private void OnClickSettingsBtn()
		{
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<SettingsGameUI>();
		}
		private void OnClickxiaochenxuBtn()
		{
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUI<XiaochenxuGameUI>(); 
		}
		private void OnClickfengxingBtn()
		{
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<ShareGameUI>();
		}
		private void OnClickqiandaoBtn()
		{
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<SignInGameUI>();
		}
		private void OnClickTiaddBtn()
		{
			GameAudioManager.PlayButtonClick();
			GameModule.UI.ShowUIAsync<StaminaAddUI>();
		}
		#endregion
	}
}
