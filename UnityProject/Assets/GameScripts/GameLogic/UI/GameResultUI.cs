using System;
using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using Cysharp.Threading.Tasks;
using HexBubble;
using Launcher;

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

		private RectTransform _rectContent;
		private RectTransform _rectPanel;
		private Text _textTitle;
		private Text _textDetail;
		private Button _btnRetry;
		private Button _btnNextLevel;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_rectPanel = FindChildComponent<RectTransform>("m_rectContent/m_rectPanel");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_rectPanel/m_textTitle");
			_textDetail = FindChildComponent<Text>("m_rectContent/m_rectPanel/m_textDetail");
			_btnRetry = FindChildComponent<Button>("m_rectContent/m_rectPanel/m_btnRetry");
			_btnNextLevel = FindChildComponent<Button>("m_rectContent/m_rectPanel/m_btnNextLevel");

			if (_btnRetry != null)
			{
				_btnRetry.onClick.RemoveAllListeners();
				_btnRetry.onClick.AddListener(OnClickRetryBtn);
			}

			if (_btnNextLevel != null)
			{
				_btnNextLevel.onClick.RemoveAllListeners();
				_btnNextLevel.onClick.AddListener(OnClickNextLevelBtn);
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
		private bool _playedResultSfx;

		private BubbleGameFlow _flow;
		private LevelManager _levelManager;

		protected override void OnCreate()
		{
			_playedResultSfx = false;
			ReadUserData();
			Refresh();
		}

		protected override void OnRefresh()
		{
			ReadUserData();
			Refresh();
		}

		private void ReadUserData()
		{
			// UserDatas[0] 允许传 BubbleGameSnapshot（装箱后是 struct）
			if (UserDatas != null && UserDatas.Length > 0 && UserDatas[0] is BubbleGameSnapshot snap)
			{
				_snapshot = snap;
				_hasSnapshot = true;
			}
			else
			{
				_hasSnapshot = false;
			}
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
			if (!_playedResultSfx)
			{
				_playedResultSfx = true;
				if (win)
					GameAudioManager.PlayWin();
				else
					GameAudioManager.PlayLose();
			}
			string levelText = LevelManager.FormatLevelTitle(LevelManager.GetActiveLevelNumber());

			if (_textTitle != null)
			{
				_textTitle.text = win ? $"{levelText} 通关" : $"{levelText} 失败";
				_textTitle.color = win ? WinColor : LoseColor;
			}

			if (_btnNextLevel != null)
			{
				_btnNextLevel.gameObject.SetActive(win);
			}

			if (_textDetail != null)
			{
				_textDetail.text =
					$"消除球数：{snap.ClearedCount}\n" +
					$"收集奖励球：{snap.BonusCollected}";
			}
		}

		#endregion

		#region 事件回调

		private void OnClickNextLevelBtn()
		{
			if (LoadingTransitionAnimator.IsTransitioning)
				return;

			if (_levelManager == null)
				_levelManager = UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (_levelManager == null)
			{
				Debug.LogError("[GameResultUI] 找不到 LevelManager，无法进入下一关");
				return;
			}

			GameAudioManager.PlayButtonClick();
			Time.timeScale = 1f;
			LevelManager mgr = _levelManager;

			LoadingTransitionAnimator.RunTransitionAsync(async () =>
			{
				GameModule.UI.CloseUI<GameResultUI>();
				mgr.LoadNextLevel();
				await UniTask.Yield();
			}, "正在进入下一关...").Forget();
		}

		private void OnClickRetryBtn()
		{
			if (LoadingTransitionAnimator.IsTransitioning)
				return;

			if (_levelManager == null)
				_levelManager = UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (_levelManager == null)
			{
				Debug.LogError("[GameResultUI] 找不到 LevelManager，无法重开");
				return;
			}

			// 重新挑战消耗 1 点体力；体力不足则直接弹出补充体力弹窗（与暂停页一致）
			if (!StaminaSystem.TryConsume(StaminaSystem.CostPerGame))
			{
				GameAudioManager.PlayError();
				GameModule.UI.ShowUIAsync<StaminaAddUI>();
				return;
			}

			GameAudioManager.PlayButtonClick();

			Time.timeScale = 1f;
			LevelManager mgr = _levelManager;

			LoadingTransitionAnimator.RunTransitionAsync(async () =>
			{
				GameModule.UI.CloseUI<GameResultUI>();
				mgr.RestartLevel();
				await UniTask.Yield();
			}, "正在重新加载关卡...").Forget();
		}

		#endregion
	}
}
