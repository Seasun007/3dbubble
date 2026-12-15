using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;

namespace GameLogic
{
	/// <summary>
	/// 道具看广告领取确认弹窗（独立预制体：Assets/AssetRaw/UI/PropAdConfirmUI.prefab）。
	/// 打开方式：GameModule.UI.ShowUIAsync&lt;PropAdConfirmUI&gt;(propType)
	/// </summary>
	[Window(UILayer.UI, location: "PropAdConfirmUI", hideTimeToClose: 0)]
	public class PropAdConfirmUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textAdTitle;
		private Text _textAdDesc;
		private Button _btnAdWatch;
		private Button _btnAdCancel;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textAdTitle = FindChildComponent<Text>("m_rectContent/DialogCard/m_textAdTitle");
			_textAdDesc = FindChildComponent<Text>("m_rectContent/DialogCard/m_textAdDesc");
			_btnAdWatch = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnAdWatch");
			_btnAdCancel = FindChildComponent<Button>("m_rectContent/DialogCard/m_btnAdCancel");

			if (_btnAdWatch != null)
			{
				_btnAdWatch.onClick.RemoveAllListeners();
				_btnAdWatch.onClick.AddListener(OnClickAdWatchBtn);
			}

			if (_btnAdCancel != null)
			{
				_btnAdCancel.onClick.RemoveAllListeners();
				_btnAdCancel.onClick.AddListener(OnClickAdCancelBtn);
			}
		}

		#endregion

		#region 弹窗数据与刷新

		private PropType _targetProp = PropType.None;

		protected override void OnCreate()
		{
			GameAudioManager.PlayPopupOpen();
			ReadUserData();
			RefreshContent();
		}

		protected override void OnRefresh()
		{
			ReadUserData();
			RefreshContent();
		}

		private void ReadUserData()
		{
			if (UserDatas != null && UserDatas.Length > 0 && UserDatas[0] is PropType prop)
			{
				_targetProp = prop;
			}
			else
			{
				_targetProp = PropType.Rainbow;
			}
		}

		private void RefreshContent()
		{
			string propName = PropSystem.GetDisplayName(_targetProp);

			if (_textAdTitle != null)
				_textAdTitle.text = $"免费领取【{propName}】";

			if (_textAdDesc != null)
				_textAdDesc.text =
					$"道具数量不足\n" +
					$"观看激励广告即可获得 +1 个【{propName}】\n" +
					$"（{PropSystem.GetShortDescription(_targetProp)}）";
		}

		#endregion

		#region 事件回调

		private void OnClickAdWatchBtn()
		{
			PropType targetProp = _targetProp;
			Close();

			if (targetProp == PropType.None)
				return;

			PropSystem.RequestRewardAdForProp(targetProp, rewarded =>
			{
				if (rewarded)
				{
					GameAudioManager.PlayReward();
					PropSystem.NotifyMessage(targetProp, $"观看广告成功，获得【{PropSystem.GetDisplayName(targetProp)}】+1");
				}
				else
				{
					PropSystem.NotifyMessage(targetProp, "未完成观看广告，未能领取道具");
				}
			});
		}

		private void OnClickAdCancelBtn()
		{
			GameAudioManager.PlayPopupClose();
			Close();
		}

		#endregion
	}
}
