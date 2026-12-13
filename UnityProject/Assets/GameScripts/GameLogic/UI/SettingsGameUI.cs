using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;

namespace GameLogic
{
	/// <summary>
	/// 主页设置弹窗（对应已有预制体：Assets/AssetRaw/UI/SettingsGameUI.prefab）。
	/// 支持背景音乐 / 音效开关与音量滑条调节，并持久化到 PlayerPrefs。
	/// </summary>
	[Window(UILayer.UI, location: "SettingsGameUI", hideTimeToClose: 0)]
	public class SettingsGameUI : UIWindow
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
		private Slider _sliderProMusic;
		private Slider _sliderProSound;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_btnClose = FindChildComponent<Button>("m_rectContent/m_btnClose");
			_btnMusic = FindChildComponent<Button>("m_rectContent/m_btnMusic");
			_textTitleMusic = FindChildComponent<Text>("m_rectContent/m_btnMusic/m_textTitleMusic");
			_btnSound = FindChildComponent<Button>("m_rectContent/m_btnSound");
			_textTitleSound = FindChildComponent<Text>("m_rectContent/m_btnSound/m_textTitleSound");
			_sliderProMusic = FindChildComponent<Slider>("m_sliderProMusic");
			_sliderProSound = FindChildComponent<Slider>("m_sliderProSound");

			if (_btnClose != null)
			{
				_btnClose.onClick.RemoveAllListeners();
				_btnClose.onClick.AddListener(OnClickCloseBtn);
			}

			if (_btnMusic != null)
			{
				_btnMusic.onClick.RemoveAllListeners();
				_btnMusic.onClick.AddListener(OnClickMusicBtn);
			}

			if (_btnSound != null)
			{
				_btnSound.onClick.RemoveAllListeners();
				_btnSound.onClick.AddListener(OnClickSoundBtn);
			}

			if (_sliderProMusic != null)
			{
				_sliderProMusic.onValueChanged.RemoveAllListeners();
				_sliderProMusic.onValueChanged.AddListener(OnSliderProMusicChange);
			}

			if (_sliderProSound != null)
			{
				_sliderProSound.onValueChanged.RemoveAllListeners();
				_sliderProSound.onValueChanged.AddListener(OnSliderProSoundChange);
			}
		}

		#endregion

		#region 状态同步

		private bool _musicMuted;
		private bool _soundMuted;
		private float _musicVolume = 1f;
		private float _soundVolume = 1f;

		protected override void OnCreate()
		{
			LoadAndApply();
		}

		protected override void OnRefresh()
		{
			LoadAndApply();
		}

		private void LoadAndApply()
		{
			_musicMuted = PlayerPrefs.GetInt(PrefsMusicMuteKey, 0) == 1;
			_soundMuted = PlayerPrefs.GetInt(PrefsSoundMuteKey, 0) == 1;
			_musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsMusicVolKey, 1f));
			_soundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsSoundVolKey, 1f));

			if (_sliderProMusic != null)
				_sliderProMusic.SetValueWithoutNotify(_musicMuted ? 0f : _musicVolume);

			if (_sliderProSound != null)
				_sliderProSound.SetValueWithoutNotify(_soundMuted ? 0f : _soundVolume);

			RefreshLabels();
			ApplyMasterAudio();
		}

		private void RefreshLabels()
		{
			if (_textTitleMusic != null)
				_textTitleMusic.text = _musicMuted ? "音乐：关" : "音乐：开";

			if (_textTitleSound != null)
				_textTitleSound.text = _soundMuted ? "音效：关" : "音效：开";
		}

		private void ApplyMasterAudio()
		{
			float effective = (_musicMuted && _soundMuted)
				? 0f
				: Mathf.Max(_musicMuted ? 0f : _musicVolume, _soundMuted ? 0f : _soundVolume);
			AudioListener.volume = Mathf.Clamp01(effective);
		}

		#endregion

		#region 事件回调

		private void OnClickCloseBtn()
		{
			Close();
		}

		private void OnClickMusicBtn()
		{
			_musicMuted = !_musicMuted;
			PlayerPrefs.SetInt(PrefsMusicMuteKey, _musicMuted ? 1 : 0);
			PlayerPrefs.Save();

			if (_sliderProMusic != null)
				_sliderProMusic.SetValueWithoutNotify(_musicMuted ? 0f : _musicVolume);

			RefreshLabels();
			ApplyMasterAudio();
		}

		private void OnClickSoundBtn()
		{
			_soundMuted = !_soundMuted;
			PlayerPrefs.SetInt(PrefsSoundMuteKey, _soundMuted ? 1 : 0);
			PlayerPrefs.Save();

			if (_sliderProSound != null)
				_sliderProSound.SetValueWithoutNotify(_soundMuted ? 0f : _soundVolume);

			RefreshLabels();
			ApplyMasterAudio();
		}

		private void OnSliderProMusicChange(float value)
		{
			_musicVolume = Mathf.Clamp01(value);
			_musicMuted = _musicVolume <= 0.001f;
			PlayerPrefs.SetFloat(PrefsMusicVolKey, _musicVolume);
			PlayerPrefs.SetInt(PrefsMusicMuteKey, _musicMuted ? 1 : 0);
			PlayerPrefs.Save();
			RefreshLabels();
			ApplyMasterAudio();
		}

		private void OnSliderProSoundChange(float value)
		{
			_soundVolume = Mathf.Clamp01(value);
			_soundMuted = _soundVolume <= 0.001f;
			PlayerPrefs.SetFloat(PrefsSoundVolKey, _soundVolume);
			PlayerPrefs.SetInt(PrefsSoundMuteKey, _soundMuted ? 1 : 0);
			PlayerPrefs.Save();
			RefreshLabels();
			ApplyMasterAudio();
		}

		#endregion
	}
}
