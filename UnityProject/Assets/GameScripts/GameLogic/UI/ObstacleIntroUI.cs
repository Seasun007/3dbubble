using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	public enum ObstacleIntroType
	{
		Lock = 0,
		Stone = 1,
	}

	/// <summary>
	/// 障碍介绍弹窗（对应预制体：Assets/AssetRaw/UIPrefab/ObstacleIntroUI.prefab）。
	///
	/// 支持多种障碍：
	///   · 锁链球（第 15 关起）：首次消除打碎锁链，第二次消除掉落；
	///   · 石头球（第 36 关起 / 35 关后开启）：无法三消与染色，需打断支撑使其悬空掉落；
	///
	/// 每种障碍各自只在首次遇到时弹出一次（PlayerPrefs 独立持久化）。
	/// </summary>
	[Window(UILayer.UI, location: "ObstacleIntroUI", hideTimeToClose: 0)]
	public class ObstacleIntroUI : UIWindow
	{
		private const string PrefsLockIntroShownKey = "HexBubble_ObstacleIntro_LockChain_Shown";
		private const string PrefsStoneIntroShownKey = "HexBubble_ObstacleIntro_Stone_Shown_v2";

		public const int LockIntroStartLevel = 15;
		public const int StoneIntroStartLevel = 36;

		public const string LockTitleText = "新障碍：黄金护盾球！";
		public const string LockDescText =
			"被金色水晶护盾包住的球，要先消除一次\n" +
			"才能震碎护盾（球会留在原地），\n" +
			"再消除一次才会真正消除掉落哦～";

		public const string StoneTitleText = "新障碍：石头球！";
		public const string StoneDescText =
			"坚硬的石头球无法通过同色三消打破，\n" +
			"需打断它上方或周围的普通球，\n" +
			"让它失去支撑直接悬空掉落哦～";

		private static ObstacleIntroType _pendingIntroType = ObstacleIntroType.Lock;
		private static bool _isShowingOrPending;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStaticState()
		{
			_pendingIntroType = ObstacleIntroType.Lock;
			_isShowingOrPending = false;
		}

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Image _imgObstacleIcon;
		private Text _textTitle;
		private Text _textDesc;
		private Button _btnConfirm;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_imgObstacleIcon = FindChildComponent<Image>("m_rectContent/DialogCard/m_imgObstacleIcon");
			_textTitle = FindChildComponent<Text>("m_rectContent/DialogCard/m_textTitle");
			_textDesc = FindChildComponent<Text>("m_rectContent/DialogCard/m_textDesc");
			_btnConfirm = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnConfirm");

			if (_btnConfirm != null)
			{
				_btnConfirm.onClick.RemoveAllListeners();
				_btnConfirm.onClick.AddListener(OnClickConfirmBtn);
			}
		}

		#endregion

		#region 判定与静态入口

		/// <summary>
		/// 按关卡号判定是否需要弹新障碍介绍：
		///   · 第 36 关起仅检测石头球介绍（35 关后开启），不会误回退到锁球提示；
		///   · 第 15~35 关检测黄金护盾球介绍；
		/// 同一时间弹窗正在加载或显示中时，忽略重复触发（防止 OnCreate/OnRefresh/OnLevelChanged 连调覆盖）。
		/// 每种障碍只弹一次。
		/// </summary>
		public static bool TryShowForLevel(int levelNumber)
		{
			if (_isShowingOrPending)
				return false;

			if (levelNumber >= StoneIntroStartLevel)
			{
				if (PlayerPrefs.GetInt(PrefsStoneIntroShownKey, 0) != 0)
					return false;

				PlayerPrefs.SetInt(PrefsStoneIntroShownKey, 1);
				PlayerPrefs.Save();
				_pendingIntroType = ObstacleIntroType.Stone;
				_isShowingOrPending = true;
				GameModule.UI.ShowUIAsync<ObstacleIntroUI>();
				return true;
			}

			if (levelNumber >= LockIntroStartLevel && PlayerPrefs.GetInt(PrefsLockIntroShownKey, 0) == 0)
			{
				PlayerPrefs.SetInt(PrefsLockIntroShownKey, 1);
				PlayerPrefs.Save();
				_pendingIntroType = ObstacleIntroType.Lock;
				_isShowingOrPending = true;
				GameModule.UI.ShowUIAsync<ObstacleIntroUI>();
				return true;
			}

			return false;
		}

		/// <summary>直接指定障碍类型弹出介绍（调试/测试用）。</summary>
		public static void ShowForObstacle(ObstacleIntroType introType)
		{
			_pendingIntroType = introType;
			_isShowingOrPending = true;
			GameModule.UI.ShowUIAsync<ObstacleIntroUI>();
		}

		/// <summary>调试/测试用：重置所有障碍的"已弹出过"标记。</summary>
		public static void ResetShownFlag()
		{
			_isShowingOrPending = false;
			PlayerPrefs.DeleteKey(PrefsLockIntroShownKey);
			PlayerPrefs.DeleteKey("HexBubble_ObstacleIntro_Stone_Shown");
			PlayerPrefs.DeleteKey(PrefsStoneIntroShownKey);
			PlayerPrefs.Save();
		}

		#endregion

		#region 生命周期

		protected override void OnCreate()
		{
			_isShowingOrPending = true;
			GameAudioManager.PlayPopupOpen();
			RefreshView();
		}

		protected override void OnRefresh()
		{
			_isShowingOrPending = true;
			RefreshView();
		}

		protected override void OnDestroy()
		{
			_isShowingOrPending = false;
		}

		private void RefreshView()
		{
			bool isStone = _pendingIntroType == ObstacleIntroType.Stone;

			if (_textTitle != null)
				_textTitle.text = isStone ? StoneTitleText : LockTitleText;

			if (_textDesc != null)
				_textDesc.text = isStone ? StoneDescText : LockDescText;

			if (_imgObstacleIcon != null)
			{
				Sprite icon = isStone
					? BallView.ResolveStoneOverlaySprite()
					: BallView.ResolveLockOverlaySprite();
				if (icon != null)
				{
					_imgObstacleIcon.sprite = icon;
					_imgObstacleIcon.preserveAspect = true;
				}
			}
		}

		#endregion

		#region 事件回调

		private void OnClickConfirmBtn()
		{
			_isShowingOrPending = false;
			GameAudioManager.PlayButtonClick();
			Close();
		}

		#endregion
	}
}
