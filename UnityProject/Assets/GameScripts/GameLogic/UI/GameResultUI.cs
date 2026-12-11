using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 结算窗口（通关 / 失败）。
	///
	/// 预制体：Assets/AssetRaw/UI/GameResultUI.prefab
	/// 节点结构：
	///   GameResultUI
	///     m_rectMask          全屏半透明遮罩，挡住底下的输入
	///     m_rectPanel         居中面板
	///       m_textTitle       通关 / 失败
	///       m_textDetail      明细三行
	///       m_btnRetry        重新开始
	///
	/// 打开方式：
	///   1. 由 GameResultBridge 在收到 BubbleGameFlow.Settled 后调用
	///      GameModule.UI.ShowUIAsync&lt;GameResultUI&gt;(snapshot)（当前采用）
	///   2. 自己订阅：构造前先 SetSource(flow)，窗口会在 OnCreate 时读 snapshot 并刷新
	///
	/// 因为 UIWindow 是纯 C# 类，没有 Update，所以这里不做轮询，
	/// 只在 OnCreate / OnRefresh 里读一次数据即可 —— 结算数据是快照，不会变。
	/// </summary>
	[Window(UILayer.UI, location: "GameResultUI", hideTimeToClose: 0)]
	public class GameResultUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectMask;
		private RectTransform _rectPanel;
		private Text _textTitle;
		private Text _textDetail;
		private Button _btnRetry;

		protected override void ScriptGenerator()
		{
			_rectMask = FindChildComponent<RectTransform>("m_rectMask");
			_rectPanel = FindChildComponent<RectTransform>("m_rectMask/m_rectPanel");
			_textTitle = FindChildComponent<Text>("m_rectMask/m_rectPanel/m_textTitle");
			_textDetail = FindChildComponent<Text>("m_rectMask/m_rectPanel/m_textDetail");
			_btnRetry = FindChildComponent<Button>("m_rectMask/m_rectPanel/m_btnRetry");

			if (_btnRetry != null)
			{
				_btnRetry.onClick.RemoveAllListeners();
				_btnRetry.onClick.AddListener(OnClickRetryBtn);
			}
		}

		#endregion

		#region 配色

		private static readonly Color WinColor = new Color(1f, 0.84f, 0.35f);
		private static readonly Color LoseColor = new Color(1f, 0.45f, 0.45f);

		#endregion

		#region 数据来源

		// 兜底用：UserDatas 里没传 snapshot 时，从场景里找。
		private BubbleGameSnapshot _snapshot;
		private bool _hasSnapshot;

		private BubbleGameFlow _flow;
		private LevelManager _levelManager;

		protected override void OnCreate()
		{
			// UserDatas[0] 允许传 BubbleGameSnapshot（装箱后是 struct）
			if (UserDatas != null && UserDatas.Length > 0 && UserDatas[0] is BubbleGameSnapshot snap)
			{
				_snapshot = snap;
				_hasSnapshot = true;
			}

			Refresh();
		}

		protected override void OnRefresh()
		{
			Refresh();
		}

		/// <summary>
		/// 允许外部在窗口创建前预设数据源（不用走 UserDatas 时）。
		/// </summary>
		public void SetSource(BubbleGameFlow flow, LevelManager levelManager)
		{
			_flow = flow;
			_levelManager = levelManager;
		}

		private void Refresh()
		{
			BubbleGameSnapshot snap = _snapshot;

			if (!_hasSnapshot)
			{
				// 没传数据就从 flow 现取一次
				if (_flow == null)
					_flow = UnityEngine.Object.FindObjectOfType<BubbleGameFlow>();

				if (_flow != null)
				{
					snap = new BubbleGameSnapshot
					{
						Result = _flow.Result,
						ClearScore = _flow.ClearScore,
						BonusScore = _flow.BonusScore,
						TotalScore = _flow.TotalScore,
						ClearedCount = _flow.ClearedCount,
						BonusCollected = _flow.BonusCollected,
					};
				}
				else
				{
					Debug.LogWarning("[GameResultUI] 既没有收到 snapshot，也找不到 BubbleGameFlow，结算内容会显示占位值");
				}
			}

			bool win = snap.Result == BubbleGameResult.Victory;

			if (_textTitle != null)
			{
				_textTitle.text = win ? "通关" : "失败";
				_textTitle.color = win ? WinColor : LoseColor;
			}

			if (_textDetail != null)
			{
				_textDetail.text =
					$"总分 {snap.TotalScore}\n" +
					$"消除 {snap.ClearedCount} 球  ·  {snap.ClearScore} 分\n" +
					$"奖励球 {snap.BonusCollected} 个  ·  {snap.BonusScore} 分";
			}
		}

		#endregion

		#region 事件回调

		private void OnClickRetryBtn()
		{
			// 先关掉自己，避免重开后结算窗口还挡着
			GameModule.UI.CloseUI<GameResultUI>();

			if (_levelManager == null)
				_levelManager = UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (_levelManager == null)
			{
				Debug.LogError("[GameResultUI] 找不到 LevelManager，无法重开");
				return;
			}

			_levelManager.RestartLevel();
		}

		#endregion
	}
}
