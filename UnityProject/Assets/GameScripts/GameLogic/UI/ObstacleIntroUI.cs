using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 锁链障碍介绍弹窗（对应预制体：Assets/AssetRaw/UIPrefab/ObstacleIntroUI.prefab）。
	///
	/// 玩法说明：
	///   · 被锁链缠住的球需要消除两次 —— 第一次先打碎锁链（球留在原地），第二次才会消除掉落；
	///   · 玩家第一次遇到带锁链球时弹出一次，之后不再重复打扰（PlayerPrefs 持久化）。
	///
	/// 打开方式：GameModule.UI.ShowUIAsync&lt;ObstacleIntroUI&gt;()
	/// 或通过静态入口 ObstacleIntroUI.TryShowForLevel(levelNumber) 自动判定。
	/// </summary>
	[Window(UILayer.UI, location: "ObstacleIntroUI", hideTimeToClose: 0)]
	public class ObstacleIntroUI : UIWindow
	{
		private const string PrefsIntroShownKey = "HexBubble_ObstacleIntro_LockChain_Shown";

		public const string TitleText = "新障碍：锁链球！";
		public const string DescText =
			"被铁链缠住的球要先消除一次才能打碎锁链（球会留在原地），\n" +
			"再消除一次才会真正消除掉落！\n" +
			"看到铁链球，记得多留一颗同色球哦～";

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
		/// 按关卡号判定是否需要弹障碍介绍：只在第一次遇到含锁链的关卡时弹一次。
		/// 锁链障碍从第 15 关开始出现（Level_15 ~ Level_32 的 lockedGrid 非空）。
		/// </summary>
		public static bool TryShowForLevel(int levelNumber)
		{
			if (levelNumber < 15)
				return false;

			if (PlayerPrefs.GetInt(PrefsIntroShownKey, 0) == 1)
				return false;

			PlayerPrefs.SetInt(PrefsIntroShownKey, 1);
			PlayerPrefs.Save();

			GameModule.UI.ShowUIAsync<ObstacleIntroUI>();
			return true;
		}

		/// <summary>调试/测试用：重置"已弹出过"标记。</summary>
		public static void ResetShownFlag()
		{
			PlayerPrefs.DeleteKey(PrefsIntroShownKey);
			PlayerPrefs.Save();
		}

		#endregion

		#region 生命周期

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			RefreshView();
		}

		protected override void OnRefresh()
		{
			RefreshView();
		}

		private void RefreshView()
		{
			if (_textTitle != null)
				_textTitle.text = TitleText;

			if (_textDesc != null)
				_textDesc.text = DescText;
		}

		#endregion

		#region 事件回调

		private void OnClickConfirmBtn()
		{
			GameAudioManager.PlayButtonClick();
			Close();
		}

		#endregion
	}
}
