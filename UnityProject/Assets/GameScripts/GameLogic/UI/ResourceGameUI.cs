using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;
namespace GameLogic
{
	[Window(UILayer.UI, location: "ResourceGameUI")]
	public class ResourceGameUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnClose;
		private Button _btnMusic;
		private Text _textTitleMusic;
		private Button _btnSound;
		private Text _textTitleSound;
		private Button _btnRetry;
		private Button _btnBack;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_btnClose = FindChildComponent<Button>("m_rectContent/m_btnClose");
			_btnMusic = FindChildComponent<Button>("m_rectContent/m_btnMusic");
			_textTitleMusic = FindChildComponent<Text>("m_rectContent/m_btnMusic/m_textTitleMusic");
			_btnSound = FindChildComponent<Button>("m_rectContent/m_btnSound");
			_textTitleSound = FindChildComponent<Text>("m_rectContent/m_btnSound/m_textTitleSound");
			_btnRetry = FindChildComponent<Button>("m_rectContent/m_btnRetry");
			_btnBack = FindChildComponent<Button>("m_rectContent/m_btnBack");
			_btnClose.onClick.RemoveAllListeners();
			_btnClose.onClick.AddListener(OnClickCloseBtn);
			_btnMusic.onClick.RemoveAllListeners();
			_btnMusic.onClick.AddListener(OnClickMusicBtn);
			_btnSound.onClick.RemoveAllListeners();
			_btnSound.onClick.AddListener(OnClickSoundBtn);
			_btnRetry.onClick.RemoveAllListeners();
			_btnRetry.onClick.AddListener(OnClickRetryBtn);
			_btnBack.onClick.RemoveAllListeners();
			_btnBack.onClick.AddListener(OnClickBackBtn);
		}

		#endregion

		#region 事件回调
		private void OnClickCloseBtn()
		{
			// 恢复游戏时间
			Time.timeScale = 1f;

			// 关闭暂停界面
			Close();
		}
		private void OnClickMusicBtn()
		{
		}
		private void OnClickSoundBtn()
		{
		}
		private void OnClickRetryBtn()
		{
			// 恢复游戏时间
			Time.timeScale = 1f;

			// 获取关卡管理器
			LevelManager levelManager =
				UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (levelManager == null)
			{
				Debug.LogError("找不到 LevelManager！");
				return;
			}

			// 关闭暂停界面
			Close();

			// 重新开始当前关卡
			levelManager.RestartLevel();

		}
		private void OnClickBackBtn()
		{
			// 恢复游戏时间
			Time.timeScale = 1f;

			// 关闭暂停界面
			Close();

			// 关闭游戏 HUD
			GameModule.UI.CloseUI<GamePlayUI>();

			// 重新打开主菜单
			GameModule.UI.ShowUIAsync<GameMainUI>();
		}
		#endregion
	}
}
