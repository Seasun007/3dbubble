using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using Cysharp.Threading.Tasks;
using HexBubble;
using Launcher;
namespace GameLogic
{
	[Window(UILayer.UI, location: "ResourceGameUI")]
	public class ResourceGameUI : UIWindow
	{
		private const string PrefsMusicMuteKey = "HexBubble_MusicMute";
		private const string PrefsSoundMuteKey = "HexBubble_SoundMute";
		private const string PrefsMusicVolKey = "HexBubble_MusicVolume";
		private const string PrefsSoundVolKey = "HexBubble_SoundVolume";

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnClose;
		private Button _btnMusic;
		private Text _textTitleMusic;
		private Button _btnSound;
		private Text _textTitleSound;
		private Button _btnRetry;
		private Button _btnBack;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_btnClose = FindChildComponent<Button>("m_rectContent/m_btnClose");
			_btnMusic = FindChildComponent<Button>("m_rectContent/m_btnMusic");
			_textTitleMusic = FindChildComponent<Text>("m_rectContent/m_btnMusic/m_textTitleMusic");
			_btnSound = FindChildComponent<Button>("m_rectContent/m_btnSound");
			_textTitleSound = FindChildComponent<Text>("m_rectContent/m_btnSound/m_textTitleSound");
			_btnRetry = FindChildComponent<Button>("m_rectContent/m_btnRetry");
			_btnBack = FindChildComponent<Button>("m_rectContent/m_btnBack");
			_btnClose.onClick.RemoveAllListeners();
			_btnClose.onClick.AddListener(OnClickCloseBtn);
			_btnMusic.onClick.RemoveAllListeners();
			_btnMusic.onClick.AddListener(OnClickMusicBtn);
			_btnSound.onClick.RemoveAllListeners();
			_btnSound.onClick.AddListener(OnClickSoundBtn);
			_btnRetry.onClick.RemoveAllListeners();
			_btnRetry.onClick.AddListener(OnClickRetryBtn);
			_btnBack.onClick.RemoveAllListeners();
			_btnBack.onClick.AddListener(OnClickBackBtn);
		}

		#endregion

		#region 关卡与音频状态同步

		private bool _musicMuted;
		private bool _soundMuted;

		protected override void RegisterEvent()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
			LevelManager.LevelChanged += OnLevelChanged;
		}

		protected override void OnCreate()
		{
			RefreshLevelText();
			LoadAndRefreshAudioState();
		}

		protected override void OnRefresh()
		{
			RefreshLevelText();
			LoadAndRefreshAudioState();
		}

		protected override void OnDestroy()
		{
			LevelManager.LevelChanged -= OnLevelChanged;
		}

		private void OnLevelChanged(int levelNumber)
		{
			if (_textTitle != null)
				_textTitle.text = LevelManager.FormatLevelTitle(levelNumber);
		}

		private void RefreshLevelText()
		{
			if (_textTitle != null)
				_textTitle.text = LevelManager.FormatLevelTitle(LevelManager.GetActiveLevelNumber());
		}

		private void LoadAndRefreshAudioState()
		{
			_musicMuted = PlayerPrefs.GetInt(PrefsMusicMuteKey, 0) == 1;
			_soundMuted = PlayerPrefs.GetInt(PrefsSoundMuteKey, 0) == 1;
			RefreshAudioLabels();
			ApplyMasterAudio();
		}

		private void RefreshAudioLabels()
		{
			if (_textTitleMusic != null)
				_textTitleMusic.text = _musicMuted ? "音乐：关" : "音乐：开";

			if (_textTitleSound != null)
				_textTitleSound.text = _soundMuted ? "音效：关" : "音效：开";
		}

		private void ApplyMasterAudio()
		{
			float musicVol = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsMusicVolKey, 1f));
			float soundVol = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsSoundVolKey, 1f));
			float effective = (_musicMuted && _soundMuted)
				? 0f
				: Mathf.Max(_musicMuted ? 0f : musicVol, _soundMuted ? 0f : soundVol);
			AudioListener.volume = Mathf.Clamp01(effective);
		}

		#endregion

		#region 事件回调
		private void OnClickCloseBtn()
		{
			// 恢复游戏时间
			Time.timeScale = 1f;

			// 关闭暂停界面
			Close();
		}
		private void OnClickMusicBtn()
		{
			_musicMuted = !_musicMuted;
			PlayerPrefs.SetInt(PrefsMusicMuteKey, _musicMuted ? 1 : 0);
			PlayerPrefs.Save();
			RefreshAudioLabels();
			ApplyMasterAudio();
		}
		private void OnClickSoundBtn()
		{
			_soundMuted = !_soundMuted;
			PlayerPrefs.SetInt(PrefsSoundMuteKey, _soundMuted ? 1 : 0);
			PlayerPrefs.Save();
			RefreshAudioLabels();
			ApplyMasterAudio();
		}
		private void OnClickRetryBtn()
		{
			if (LoadingTransitionAnimator.IsTransitioning)
				return;

			// 获取关卡管理器（先检查，避免找不到时白扣体力）
			LevelManager levelManager =
				UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (levelManager == null)
			{
				Debug.LogError("找不到 LevelManager！");
				return;
			}

			// 重新开始消耗 1 点体力；体力不足则直接弹出补充体力弹窗（看完广告 +1 即可直接重开）
			if (!StaminaSystem.TryConsume(StaminaSystem.CostPerGame))
			{
				GameModule.UI.ShowUIAsync<StaminaAddUI>();
				return;
			}

			// 恢复游戏时间并通过过场动画平滑重建当前关卡
			Time.timeScale = 1f;

			LoadingTransitionAnimator.RunTransitionAsync(async () =>
			{
				Close();
				levelManager.RestartLevel();
				await UniTask.Yield();
			}, "正在重新加载关卡...").Forget();
		}
		private void OnClickBackBtn()
		{
			if (LoadingTransitionAnimator.IsTransitioning)
				return;

			// 返回主菜单时先锁定局内瞄准发射，避免过场期间误操作
			BubbleGameFlow.IsInMainMenu = true;
			Time.timeScale = 1f;

			LoadingTransitionAnimator.RunTransitionAsync(async () =>
			{
				Close();
				GameModule.UI.CloseUI<GamePlayUI>();
				await GameModule.UI.ShowUIAsyncAwait<GameMainUI>();
			}, "正在返回主页...").Forget();
		}
		#endregion
	}
}
