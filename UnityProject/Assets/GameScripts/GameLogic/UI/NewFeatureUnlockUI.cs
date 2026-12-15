using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 渐进式「新功能！」道具解锁弹窗（对应预制体：Assets/AssetRaw/UI/NewFeatureUnlockUI.prefab）。
	///   - 第 2 关：解锁「彩虹球」并免费送 +1；
	///   - 第 3 关：解锁「追踪球」并免费送 +1；
	///   - 第 4 关：解锁「染色球」并免费送 +1；
	/// 每个道具只弹一次（持久化至 PlayerPrefs），避免重复打扰。
	/// </summary>
	[Window(UILayer.UI, location: "NewFeatureUnlockUI", hideTimeToClose: 0)]
	public class NewFeatureUnlockUI : UIWindow
	{
		private const string PrefsUnlockedPrefix = "HexBubble_FeatureUnlock_";

		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textPropName;
		private Image _imgPropIcon;
		private Text _textPropDesc;
		private Button _btnConfirm;
		private GameObject _goIconRainbow;
		private GameObject _goIconHoming;
		private GameObject _goIconDye;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textPropName = FindChildComponent<Text>("m_rectContent/DialogCard/RibbonTag/m_textPropName");
			_imgPropIcon = FindChildComponent<Image>("m_rectContent/DialogCard/m_imgPropIcon");
			_textPropDesc = FindChildComponent<Text>("m_rectContent/DialogCard/m_textPropDesc");
			_btnConfirm = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnConfirm");
			_goIconRainbow = FindChild("m_rectContent/DialogCard/m_imgPropIcon/m_goIconRainbow").gameObject;
			_goIconHoming = FindChild("m_rectContent/DialogCard/m_imgPropIcon/m_goIconHoming").gameObject;
			_goIconDye = FindChild("m_rectContent/DialogCard/m_imgPropIcon/m_goIconDye").gameObject;

			if (_btnConfirm != null)
			{
				_btnConfirm.onClick.RemoveAllListeners();
				_btnConfirm.onClick.AddListener(OnClickConfirmBtn);
			}
		}

		#endregion

		#region 解锁判定与静态入口

		private PropType _unlockedProp = PropType.Rainbow;

		/// <summary>
		/// 根据当前关卡号检查是否到达新道具解锁里程碑（第2关彩虹球 / 第3关追踪球 / 第4关染色球）。
		/// 若尚未弹出过则自动标记已解锁、免费赠送 +1 并打开弹窗。
		/// </summary>
		public static bool TryShowForLevel(int levelNumber)
		{
			PropType prop = GetUnlockPropForLevel(levelNumber);
			if (prop == PropType.None)
				return false;

			string key = PrefsUnlockedPrefix + (int)prop;
			if (PlayerPrefs.GetInt(key, 0) == 1)
				return false;

			PlayerPrefs.SetInt(key, 1);
			PlayerPrefs.Save();

			PropSystem.Unlock(prop);
			PropSystem.AddCount(prop, 1);
			GameModule.UI.ShowUIAsync<NewFeatureUnlockUI>(prop);
			return true;
		}

		public static PropType GetUnlockPropForLevel(int levelNumber)
		{
			switch (levelNumber)
			{
				case 2: return PropType.Rainbow;
				case 3: return PropType.Homing;
				case 4: return PropType.Dye;
				default: return PropType.None;
			}
		}

		protected override void OnCreate()
		{
			GameAudioManager.PlayReward();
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
			if (UserDatas != null && UserDatas.Length > 0 && UserDatas[0] is PropType p && p != PropType.None)
				_unlockedProp = p;
			else
				_unlockedProp = PropType.Rainbow;
		}

		private void RefreshView()
		{
			string propName = PropSystem.GetDisplayName(_unlockedProp);

			if (_textPropName != null)
				_textPropName.text = $"解锁【{propName}】";

			if (_textPropDesc != null)
			{
				_textPropDesc.text =
					$"已免费赠送 +1 个【{propName}】！\n" +
					$"{PropSystem.GetShortDescription(_unlockedProp)}\n" +
					$"点击右侧道具图标即可激活使用";
			}

			if (_goIconRainbow != null) _goIconRainbow.SetActive(_unlockedProp == PropType.Rainbow);
			if (_goIconHoming != null) _goIconHoming.SetActive(_unlockedProp == PropType.Homing);
			if (_goIconDye != null) _goIconDye.SetActive(_unlockedProp == PropType.Dye);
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
