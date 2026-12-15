using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 补充体力弹窗（对应预制体：Assets/AssetRaw/UI/StaminaAddUI.prefab）。
	/// 由主页体力栏「+」按钮打开，展示当前体力与恢复倒计时，支持看广告领取 +1 体力。
	/// </summary>
	[Window(UILayer.UI, location: "StaminaAddUI", hideTimeToClose: 0)]
	public class StaminaAddUI : UIWindow
	{
		/// <summary>看广告领体力回调钩子：参数 onCompleted(是否看完广告)。留空时本地测试直接发放 +1。</summary>
		public static Action<Action<bool>> RewardAdHandler;

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnClose;
		private Text _textStaminaInfo;
		private Button _btnWatchAd;
		private Text _textWatchBtn;
		private Button _btnCancel;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/DialogCard/HeaderBanner/m_textTitle");
			_btnClose = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnClose");
			_textStaminaInfo = FindChildComponent<Text>("m_rectContent/DialogCard/m_textStaminaInfo");
			_btnWatchAd = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnWatchAd");
			_textWatchBtn = FindChildComponent<Text>("m_rectContent/DialogCard/m_btnWatchAd/m_textWatchBtn");
			_btnCancel = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnCancel");

			if (_btnClose != null)
			{
				_btnClose.onClick.RemoveAllListeners();
				_btnClose.onClick.AddListener(OnClickCloseBtn);
			}

			if (_btnWatchAd != null)
			{
				_btnWatchAd.onClick.RemoveAllListeners();
				_btnWatchAd.onClick.AddListener(OnClickWatchAdBtn);
			}

			if (_btnCancel != null)
			{
				_btnCancel.onClick.RemoveAllListeners();
				_btnCancel.onClick.AddListener(OnClickCancelBtn);
			}
		}

		#endregion

		#region 状态刷新

		protected override void RegisterEvent()
		{
			StaminaSystem.StaminaChanged -= OnStaminaChanged;
			StaminaSystem.StaminaChanged += OnStaminaChanged;
		}

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			RefreshInfo();
		}

		protected override void OnRefresh()
		{
			RefreshInfo();
		}

		protected override void OnDestroy()
		{
			StaminaSystem.StaminaChanged -= OnStaminaChanged;
		}

		private void OnStaminaChanged(int current, int max)
		{
			RefreshInfo();
		}

		private void RefreshInfo()
		{
			if (_textStaminaInfo == null)
				return;

			int cur = StaminaSystem.CurrentStamina;
			int max = StaminaSystem.MaxStamina;

			if (StaminaSystem.IsFull)
			{
				_textStaminaInfo.text = $"当前体力：{cur}/{max}（已满）\n观看激励广告仍可额外获得 +1 体力";
			}
			else
			{
				int sec = StaminaSystem.SecondsToNextRecover;
				string mmss = $"{sec / 60:D2}:{sec % 60:D2}";
				_textStaminaInfo.text = $"当前体力：{cur}/{max}（{mmss} 后自动恢复 +1）\n观看激励广告可立即获得 +1 体力";
			}
		}

		#endregion

		#region 事件回调

		private void OnClickCloseBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();
		}

		private void OnClickCancelBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();
		}

		private void OnClickWatchAdBtn()
		{
			if (RewardAdHandler != null)
			{
				RewardAdHandler.Invoke(rewarded =>
				{
					if (rewarded)
					{
						StaminaSystem.AddStamina(1, allowExceedMax: true);
						GameAudioManager.PlayReward();
						Close();
					}
				});
				return;
			}

			// 本地未接广告 SDK 时直接发放 +1 体力方便测试
			StaminaSystem.AddStamina(1, allowExceedMax: true);
			GameAudioManager.PlayReward();
			Close();
		}

		#endregion
	}
}
