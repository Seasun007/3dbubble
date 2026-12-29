using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 分享有礼弹窗（对应预制体：Assets/AssetRaw/UI/ShareGameUI.prefab）。
	/// 每日首次分享可领取体力 +1、彩虹球 +1、追踪球 +1；预留 ShareHandler 接入真实小游戏分享 SDK。
	/// </summary>
	[Window(UILayer.UI, location: "ShareGameUI", hideTimeToClose: 0)]
	public class ShareGameUI : UIWindow
	{
		private const string PrefsLastShareDateKey = "HexBubble_Share_LastDate";

		/// <summary>外部平台分享钩子：参数为 onCompleted(是否分享成功)。留空时本地测试直接视为成功。</summary>
		public static Action<Action<bool>> ShareHandler;

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnClose;
		private Text _textDesc;
		private Text _textStatus;
		private Button _btnShare;
		private Text _textShareBtn;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/DialogCard/HeaderBanner/m_textTitle");
			_btnClose = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnClose");
			_textDesc = FindChildComponent<Text>("m_rectContent/DialogCard/m_textDesc");
			_textStatus = FindChildComponent<Text>("m_rectContent/DialogCard/m_textStatus");
			_btnShare = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnShare");
			_textShareBtn = FindChildComponent<Text>("m_rectContent/DialogCard/m_btnShare/m_textShareBtn");

			if (_btnClose != null)
			{
				_btnClose.onClick.RemoveAllListeners();
				_btnClose.onClick.AddListener(OnClickCloseBtn);
			}

			if (_btnShare != null)
			{
				_btnShare.onClick.RemoveAllListeners();
				_btnShare.onClick.AddListener(OnClickShareBtn);
			}
		}

		#endregion

		#region 状态刷新

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			RefreshView();
		}

		protected override void OnRefresh()
		{
			RefreshView();
		}

		private static bool HasClaimedToday()
		{
			string today = DateTime.Now.ToString("yyyy-MM-dd");
			return PlayerPrefs.GetString(PrefsLastShareDateKey, string.Empty) == today;
		}

		private void RefreshView()
		{
			bool claimed = HasClaimedToday();

			if (_textStatus != null)
			{
				_textStatus.text = claimed
					? "今日分享好礼已领取，明天再来吧！"
					: "今日可领取 1 次分享好礼（体力+1、彩虹球+1、追踪球+1）";
			}

			if (_textShareBtn != null)
				_textShareBtn.text = claimed ? "继续分享给好友" : "立即分享领奖";

			if (_btnShare != null)
				_btnShare.interactable = true;
		}

		private void GrantShareReward()
		{
			if (HasClaimedToday())
				return;

			string today = DateTime.Now.ToString("yyyy-MM-dd");
			PlayerPrefs.SetString(PrefsLastShareDateKey, today);
			PlayerPrefs.Save();

			StaminaSystem.AddStamina(1, allowExceedMax: true);
			PropSystem.AddCount(PropType.Rainbow, 1);
			PropSystem.AddCount(PropType.Homing, 1);
			GameAudioManager.PlayReward();

			RefreshView();
		}

		#endregion

		#region 事件回调

		private void OnClickCloseBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();
		}

		private void OnClickShareBtn()
		{
			bool alreadyClaimed = HasClaimedToday();

			if (ShareHandler != null)
			{
				ShareHandler.Invoke(success =>
				{
					if (success && !alreadyClaimed)
						GrantShareReward();
				});
				return;
			}

			// 本地未接分享 SDK 时直接发放奖励方便测试
			if (!alreadyClaimed)
				GrantShareReward();
		}

		#endregion
	}
}
