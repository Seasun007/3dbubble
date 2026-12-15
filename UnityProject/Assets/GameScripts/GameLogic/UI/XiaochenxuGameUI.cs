using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 小程序奖励弹窗（对应预制体：Assets/AssetRaw/UI/XiaochenxuGameUI.prefab）。
	///   1. 添加到我的小程序：领取 体力 +2、彩虹球 +1（一次性）；
	///   2. 添加到桌面：领取 体力 +2、追踪球 +1、染色球 +1（一次性）；
	///   3. 预留微信/抖音小游戏平台校验钩子，未接入时本地点击直接发放便于测试。
	/// </summary>
	[Window(UILayer.UI, location: "XiaochenxuGameUI")]
	public class XiaochenxuGameUI : UIWindow
	{
		private const string PrefsMiniProgramClaimedKey = "HexBubble_Reward_AddMiniProgram";
		private const string PrefsDesktopClaimedKey = "HexBubble_Reward_AddDesktop";

		/// <summary>「添加到我的小程序」平台引导/校验钩子：回调 onCompleted(是否可领取)。留空则本地测试直接发放。</summary>
		public static Action<Action<bool>> AddToMiniProgramHandler;

		/// <summary>「添加到桌面」平台引导/校验钩子：回调 onCompleted(是否可领取)。留空则本地测试直接发放。</summary>
		public static Action<Action<bool>> AddToDesktopHandler;

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Button _btnClose;
		private Text _textTitle;
		private Button _btnAddMiniProgram;
		private Text _textMiniProgramBtn;
		private Button _btnAddDesktop;
		private Text _textDesktopBtn;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_btnClose = FindChildComponent<Button>("m_rectContent/m_btnClose");
			_textTitle = FindChildComponent<Text>("m_textTitle");
			_btnAddMiniProgram = FindChildComponent<Button>("MiniProgramCard/m_btnAddMiniProgram");
			_textMiniProgramBtn = FindChildComponent<Text>("MiniProgramCard/m_btnAddMiniProgram/m_textMiniProgramBtn");
			_btnAddDesktop = FindChildComponent<Button>("DesktopCard/m_btnAddDesktop");
			_textDesktopBtn = FindChildComponent<Text>("DesktopCard/m_btnAddDesktop/m_textDesktopBtn");

			if (_btnClose != null)
			{
				_btnClose.onClick.RemoveAllListeners();
				_btnClose.onClick.AddListener(OnClickCloseBtn);
			}

			if (_btnAddMiniProgram != null)
			{
				_btnAddMiniProgram.onClick.RemoveAllListeners();
				_btnAddMiniProgram.onClick.AddListener(OnClickAddMiniProgramBtn);
			}

			if (_btnAddDesktop != null)
			{
				_btnAddDesktop.onClick.RemoveAllListeners();
				_btnAddDesktop.onClick.AddListener(OnClickAddDesktopBtn);
			}
		}

		#endregion

		#region 奖励状态与发放

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			RefreshRewardButtons();
		}

		protected override void OnRefresh()
		{
			RefreshRewardButtons();
		}

		private static bool IsMiniProgramClaimed()
		{
			return PlayerPrefs.GetInt(PrefsMiniProgramClaimedKey, 0) == 1;
		}

		private static bool IsDesktopClaimed()
		{
			return PlayerPrefs.GetInt(PrefsDesktopClaimedKey, 0) == 1;
		}

		private void RefreshRewardButtons()
		{
			bool miniClaimed = IsMiniProgramClaimed();
			if (_btnAddMiniProgram != null)
				_btnAddMiniProgram.interactable = !miniClaimed;
			if (_textMiniProgramBtn != null)
				_textMiniProgramBtn.text = miniClaimed ? "已领取" : "领取奖励";

			bool deskClaimed = IsDesktopClaimed();
			if (_btnAddDesktop != null)
				_btnAddDesktop.interactable = !deskClaimed;
			if (_textDesktopBtn != null)
				_textDesktopBtn.text = deskClaimed ? "已领取" : "领取奖励";
		}

		private void GrantMiniProgramReward()
		{
			if (IsMiniProgramClaimed())
				return;

			PlayerPrefs.SetInt(PrefsMiniProgramClaimedKey, 1);
			PlayerPrefs.Save();

			StaminaSystem.AddStamina(2, allowExceedMax: true);
			PropSystem.AddCount(PropType.Rainbow, 1);
			GameAudioManager.PlayReward();

			RefreshRewardButtons();
			Debug.Log("[XiaochenxuGameUI] 已领取「添加小程序」奖励：体力 +2、彩虹球 +1");
		}

		private void GrantDesktopReward()
		{
			if (IsDesktopClaimed())
				return;

			PlayerPrefs.SetInt(PrefsDesktopClaimedKey, 1);
			PlayerPrefs.Save();

			StaminaSystem.AddStamina(2, allowExceedMax: true);
			PropSystem.AddCount(PropType.Homing, 1);
			PropSystem.AddCount(PropType.Dye, 1);
			GameAudioManager.PlayReward();

			RefreshRewardButtons();
			Debug.Log("[XiaochenxuGameUI] 已领取「添加桌面」奖励：体力 +2、追踪球 +1、染色球 +1");
		}

		#endregion

		#region 事件回调

		private void OnClickCloseBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();
		}

		private void OnClickAddMiniProgramBtn()
		{
			if (IsMiniProgramClaimed())
				return;

			if (AddToMiniProgramHandler != null)
			{
				AddToMiniProgramHandler.Invoke(success =>
				{
					if (success)
						GrantMiniProgramReward();
				});
				return;
			}

			// 本地未接小游戏平台校验时直接发放方便测试
			GrantMiniProgramReward();
		}

		private void OnClickAddDesktopBtn()
		{
			if (IsDesktopClaimed())
				return;

			if (AddToDesktopHandler != null)
			{
				AddToDesktopHandler.Invoke(success =>
				{
					if (success)
						GrantDesktopReward();
				});
				return;
			}

			// 本地未接小游戏平台校验时直接发放方便测试
			GrantDesktopReward();
		}

		#endregion
	}
}
