using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;

namespace GameLogic
{
	[Window(UILayer.UI, location: "XiaochenxuGameUI")]
	public class XiaochenxuGameUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Button _btnClose;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_btnClose = FindChildComponent<Button>("m_rectContent/m_btnClose");
			_btnClose.onClick.RemoveAllListeners();
			_btnClose.onClick.AddListener(OnClickCloseBtn);
		}

		#endregion

		#region 事件回调
		private void OnClickCloseBtn()
		{
			Close();
		}
		#endregion
	}
}
