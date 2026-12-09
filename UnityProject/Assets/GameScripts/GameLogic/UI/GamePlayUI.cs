using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;

namespace GameLogic
{
	[Window(UILayer.UI, location: "GamePlayUI")]
	public class GamePlayUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnSettings;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_btnSettings = FindChildComponent<Button>("m_rectContent/m_btnSettings");
			_btnSettings.onClick.RemoveAllListeners();
			_btnSettings.onClick.AddListener(OnClickSettingsBtn);
		}

		#endregion

		#region 事件回调
		private void OnClickSettingsBtn()
		{
			Time.timeScale = 0f;
			GameModule.UI.ShowUIAsync<ResourceGameUI>();
		}
	}
		#endregion
	
}
