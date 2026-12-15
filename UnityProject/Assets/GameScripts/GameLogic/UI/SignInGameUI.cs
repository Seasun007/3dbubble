using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 七日签到弹窗（对应预制体：Assets/AssetRaw/UI/SignInGameUI.prefab）。
	/// 支持每日签到领取真实体力/道具奖励，以及看广告双倍领取；进度持久化到 PlayerPrefs。
	/// </summary>
	[Window(UILayer.UI, location: "SignInGameUI", hideTimeToClose: 0)]
	public class SignInGameUI : UIWindow
	{
		private const string PrefsClaimedDaysKey = "HexBubble_SignIn_ClaimedDays";
		private const string PrefsLastClaimDateKey = "HexBubble_SignIn_LastDate";

		/// <summary>广告双倍领取钩子：参数 onCompleted(是否看完广告)。留空时本地测试直接发放双倍。</summary>
		public static Action<Action<bool>> DoubleRewardAdHandler;

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnClose;
		private Text _textDay1State;
		private Text _textDay2State;
		private Text _textDay3State;
		private Text _textDay4State;
		private Text _textDay5State;
		private Text _textDay6State;
		private Text _textDay7State;
		private Text _textSignTip;
		private Button _btnClaim;
		private Text _textClaimBtn;
		private Button _btnDoubleClaim;
		private Text _textDoubleBtn;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/DialogCard/HeaderBanner/m_textTitle");
			_btnClose = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnClose");
			_textDay1State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_1/m_textDay1State");
			_textDay2State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_2/m_textDay2State");
			_textDay3State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_3/m_textDay3State");
			_textDay4State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_4/m_textDay4State");
			_textDay5State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_5/m_textDay5State");
			_textDay6State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_6/m_textDay6State");
			_textDay7State = FindChildComponent<Text>("m_rectContent/DialogCard/DaySlot_7/m_textDay7State");
			_textSignTip = FindChildComponent<Text>("m_rectContent/DialogCard/m_textSignTip");
			_btnClaim = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnClaim");
			_textClaimBtn = FindChildComponent<Text>("m_rectContent/DialogCard/m_btnClaim/m_textClaimBtn");
			_btnDoubleClaim = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnDoubleClaim");
			_textDoubleBtn = FindChildComponent<Text>("m_rectContent/DialogCard/m_btnDoubleClaim/m_textDoubleBtn");

			if (_btnClose != null)
			{
				_btnClose.onClick.RemoveAllListeners();
				_btnClose.onClick.AddListener(OnClickCloseBtn);
			}

			if (_btnClaim != null)
			{
				_btnClaim.onClick.RemoveAllListeners();
				_btnClaim.onClick.AddListener(OnClickClaimBtn);
			}

			if (_btnDoubleClaim != null)
			{
				_btnDoubleClaim.onClick.RemoveAllListeners();
				_btnDoubleClaim.onClick.AddListener(OnClickDoubleClaimBtn);
			}
		}

		#endregion

		#region 签到逻辑

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			RefreshView();
		}

		protected override void OnRefresh()
		{
			RefreshView();
		}

		private static int GetClaimedDays()
		{
			return Mathf.Clamp(PlayerPrefs.GetInt(PrefsClaimedDaysKey, 0), 0, 7);
		}

		private static bool HasSignedToday()
		{
			string today = DateTime.Now.ToString("yyyy-MM-dd");
			return PlayerPrefs.GetString(PrefsLastClaimDateKey, string.Empty) == today;
		}

		private void RefreshView()
		{
			int claimedDays = GetClaimedDays();
			bool signedToday = HasSignedToday();
			int displayClaimed = (claimedDays >= 7 && !signedToday) ? 0 : claimedDays;
			int nextDay = claimedDays >= 7 ? 1 : claimedDays + 1;
			bool canClaim = !signedToday;

			Text[] stateTexts =
			{
				_textDay1State, _textDay2State, _textDay3State, _textDay4State,
				_textDay5State, _textDay6State, _textDay7State
			};

			for (int i = 0; i < stateTexts.Length; i++)
			{
				Text t = stateTexts[i];
				if (t == null)
					continue;

				int day = i + 1;
				if (day <= displayClaimed)
				{
					t.text = "已领取";
					t.color = new Color(0.45f, 0.45f, 0.45f, 1f);
				}
				else if (day == nextDay && canClaim)
				{
					t.text = "今日可领";
					t.color = new Color(0.12f, 0.58f, 0.18f, 1f);
				}
				else
				{
					t.text = "未解锁";
					t.color = new Color(0.65f, 0.48f, 0.32f, 1f);
				}
			}

			if (_textSignTip != null)
			{
				_textSignTip.text = signedToday
					? $"今日已签到（累计 {claimedDays}/7 天），明天可继续领取"
					: $"今日可签到领取第 {nextDay} 天奖励";
			}

			if (_btnClaim != null)
				_btnClaim.interactable = canClaim;

			if (_btnDoubleClaim != null)
				_btnDoubleClaim.interactable = canClaim;

			if (_textClaimBtn != null)
				_textClaimBtn.text = canClaim ? "立即签到" : "今日已签";
		}

		private void ExecuteSignIn(int multiplier)
		{
			if (HasSignedToday())
				return;

			int claimedDays = GetClaimedDays();
			int dayToClaim = claimedDays >= 7 ? 1 : claimedDays + 1;
			int m = Mathf.Max(1, multiplier);

			switch (dayToClaim)
			{
				case 1:
					StaminaSystem.AddStamina(2 * m, allowExceedMax: true);
					break;
				case 2:
					PropSystem.AddCount(PropType.Rainbow, 1 * m);
					break;
				case 3:
					PropSystem.AddCount(PropType.Homing, 1 * m);
					break;
				case 4:
					StaminaSystem.AddStamina(3 * m, allowExceedMax: true);
					break;
				case 5:
					PropSystem.AddCount(PropType.Dye, 1 * m);
					break;
				case 6:
					PropSystem.AddCount(PropType.Rainbow, 2 * m);
					break;
				case 7:
					StaminaSystem.AddStamina(5 * m, allowExceedMax: true);
					PropSystem.AddCount(PropType.Rainbow, 1 * m);
					PropSystem.AddCount(PropType.Homing, 1 * m);
					PropSystem.AddCount(PropType.Dye, 1 * m);
					break;
			}

			PlayerPrefs.SetInt(PrefsClaimedDaysKey, dayToClaim);
			PlayerPrefs.SetString(PrefsLastClaimDateKey, DateTime.Now.ToString("yyyy-MM-dd"));
			PlayerPrefs.Save();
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

		private void OnClickClaimBtn()
		{
			ExecuteSignIn(1);
		}

		private void OnClickDoubleClaimBtn()
		{
			if (HasSignedToday())
				return;

			if (DoubleRewardAdHandler != null)
			{
				DoubleRewardAdHandler.Invoke(rewarded =>
				{
					if (rewarded)
						ExecuteSignIn(2);
				});
				return;
			}

			// 本地未接广告 SDK 时直接发放双倍方便测试
			ExecuteSignIn(2);
		}

		#endregion
	}
}
