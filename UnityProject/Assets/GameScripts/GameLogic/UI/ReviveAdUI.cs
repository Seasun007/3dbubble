using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 弹药耗尽「看广告复活续命 +5 发」弹窗（独立预制体：Assets/AssetRaw/UIPrefab/ReviveAdUI.prefab）。
	/// 由 GameResultBridge 监听 BubbleGameFlow.ReviveRequested 自动打开。
	/// </summary>
	[Window(UILayer.UI, location: "ReviveAdUI", hideTimeToClose: 0)]
	public class ReviveAdUI : UIWindow
	{
		public const int DefaultReviveShots = 5;

		/// <summary>
		/// 微信/抖音激励视频广告回调钩子：参数 onCompleted(是否完整看完广告)。
		/// 留空时本地调试默认直接视为观看成功并复活 +5 发。
		/// </summary>
		public static Action<Action<bool>> RewardAdHandler;

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Text _textDesc;
		private Button _btnRevive;
		private Button _btnGiveUp;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/DialogCard/m_textTitle");
			_textDesc = FindChildComponent<Text>("m_rectContent/DialogCard/m_textDesc");
			_btnRevive = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnRevive");
			_btnGiveUp = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnGiveUp");

			if (_btnRevive != null)
			{
				_btnRevive.onClick.RemoveAllListeners();
				_btnRevive.onClick.AddListener(OnClickReviveBtn);
			}

			if (_btnGiveUp != null)
			{
				_btnGiveUp.onClick.RemoveAllListeners();
				_btnGiveUp.onClick.AddListener(OnClickGiveUpBtn);
			}
		}

		#endregion

		#region 数据刷新

		private BubbleGameFlow _flow;
		private int _remainingBalls;

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			ReadUserData();
			RefreshView();
		}

		protected override void OnRefresh()
		{
			ReadUserData();
			RefreshView();
		}

		private void ReadUserData()
		{
			_flow = UnityEngine.Object.FindObjectOfType<BubbleGameFlow>();
			if (UserDatas != null && UserDatas.Length > 0 && UserDatas[0] is int balls)
				_remainingBalls = balls;
			else
				_remainingBalls = _flow != null ? _flow.RemainingBalls : 0;
		}

		private void RefreshView()
		{
			if (_textTitle != null)
				_textTitle.text = "就差一点通关！";

			if (_textDesc != null)
			{
				int leftChances = _flow != null ? Mathf.Max(1, _flow.RemainingReviveChances) : 1;
				_textDesc.text =
					$"盘面仅剩 {_remainingBalls} 颗球！\n" +
					$"观看激励广告立即获得 +{DefaultReviveShots} 发继续挑战\n" +
					$"（本局剩余复活次数：{leftChances}）";
			}
		}

		#endregion

		#region 事件回调

		private void OnClickReviveBtn()
		{
			GameAudioManager.PlayButtonClick();

			if (RewardAdHandler != null)
			{
				RewardAdHandler.Invoke(rewarded =>
				{
					if (rewarded)
						ExecuteRevive();
				});
				return;
			}

			// 本地未接广告 SDK 时直接复活 +5 发方便测试
			ExecuteRevive();
		}

		private void ExecuteRevive()
		{
			GameAudioManager.PlayReward();
			Close();
			Time.timeScale = 1f;

			if (_flow == null)
				_flow = UnityEngine.Object.FindObjectOfType<BubbleGameFlow>();

			_flow?.CompleteRevive(DefaultReviveShots);
		}

		private void OnClickGiveUpBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();

			if (_flow == null)
				_flow = UnityEngine.Object.FindObjectOfType<BubbleGameFlow>();

			_flow?.DeclineRevive();
		}

		#endregion
	}
}
