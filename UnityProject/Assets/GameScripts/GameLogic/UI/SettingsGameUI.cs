using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 主页设置弹窗（对应已有预制体：Assets/AssetRaw/UI/SettingsGameUI.prefab）。
	/// 支持背景音乐 / 音效独立开关与音量滑条调节，并持久化到 PlayerPrefs。
	/// </summary>
	[Window(UILayer.UI, location: "SettingsGameUI", hideTimeToClose: 0)]
	public class SettingsGameUI : UIWindow
	{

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
			GameAudioManager.PlayPopupOpen();
			LoadAndApply();
		}

		protected override void OnRefresh()
		{
			LoadAndApply();
		}

		private void LoadAndApply()
		{
			_musicMuted = GameAudioManager.IsMusicMuted;
			_soundMuted = GameAudioManager.IsSoundMuted;
			_musicVolume = GameAudioManager.MusicVolume;
			_soundVolume = GameAudioManager.SoundVolume;

			if (_sliderProMusic != null)
				_sliderProMusic.SetValueWithoutNotify(_musicMuted ? 0f : _musicVolume);

			if (_sliderProSound != null)
				_sliderProSound.SetValueWithoutNotify(_soundMuted ? 0f : _soundVolume);

			RefreshLabels();
		}

		private void RefreshLabels()
		{
			if (_textTitleMusic != null)
				_textTitleMusic.text = _musicMuted ? "音乐：关" : "音乐：开";

			if (_textTitleSound != null)
				_textTitleSound.text = _soundMuted ? "音效：关" : "音效：开";
		}

		#endregion

		#region 事件回调

		private void OnClickCloseBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();
		}

		private void OnClickMusicBtn()
		{
			_musicMuted = !GameAudioManager.IsMusicMuted;
			GameAudioManager.SetMusicMuted(_musicMuted);
			GameAudioManager.PlayButtonClick();

			if (_sliderProMusic != null)
				_sliderProMusic.SetValueWithoutNotify(_musicMuted ? 0f : GameAudioManager.MusicVolume);

			RefreshLabels();
		}

		private void OnClickSoundBtn()
		{
			_soundMuted = !GameAudioManager.IsSoundMuted;
			GameAudioManager.SetSoundMuted(_soundMuted);
			if (!_soundMuted)
				GameAudioManager.PlayButtonClick();

			if (_sliderProSound != null)
				_sliderProSound.SetValueWithoutNotify(_soundMuted ? 0f : GameAudioManager.SoundVolume);

			RefreshLabels();
		}

		private void OnSliderProMusicChange(float value)
		{
			_musicVolume = Mathf.Clamp01(value);
			_musicMuted = _musicVolume <= 0.001f;
			GameAudioManager.SetMusicVolume(_musicVolume);
			GameAudioManager.SetMusicMuted(_musicMuted);
			RefreshLabels();
		}

		private void OnSliderProSoundChange(float value)
		{
			_soundVolume = Mathf.Clamp01(value);
			_soundMuted = _soundVolume <= 0.001f;
			GameAudioManager.SetSoundVolume(_soundVolume);
			GameAudioManager.SetSoundMuted(_soundMuted);
			RefreshLabels();
		}

		#endregion
	}
}
