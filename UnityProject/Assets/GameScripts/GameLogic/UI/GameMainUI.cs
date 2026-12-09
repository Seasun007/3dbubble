using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using UnityEngine.SceneManagement;
using Cysharp.Threading.Tasks;
using HexBubble;
namespace GameLogic
{
	[Window(UILayer.UI, location: "GameMainUI")]
	public class GameMainUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Text _textInfo;
		private Button _btnOpenGame;
		private Button _btnExitGame;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_textInfo = FindChildComponent<Text>("m_rectContent/m_textInfo");
			_btnOpenGame = FindChildComponent<Button>("m_rectContent/m_btnOpenGame");
			_btnExitGame = FindChildComponent<Button>("m_rectContent/m_btnExitGame");
			_btnOpenGame.onClick.RemoveAllListeners();
			_btnOpenGame.onClick.AddListener(OnClickOpenGameBtn);
			_btnExitGame.onClick.RemoveAllListeners();
			_btnExitGame.onClick.AddListener(OnClickExitGameBtn);
		}

		#endregion

		#region 事件回调
		private void OnClickOpenGameBtn()
		{
			// 获取关卡管理器
			LevelManager levelManager =
				UnityEngine.Object.FindObjectOfType<LevelManager>();

			if (levelManager == null)
			{
				Debug.LogError("找不到 LevelManager！");
				return;
			}

			// 重新初始化当前关卡
			levelManager.RestartLevel();
			StartGameAsync().Forget();
		}

		private async UniTaskVoid StartGameAsync()
		{
			// 打开游戏过程 UI
			await GameModule.UI.ShowUIAsyncAwait<GamePlayUI>();

			// 关闭主菜单
			Close();
		}
		private void OnClickExitGameBtn()
		{

			Application.Quit();
		}
		#endregion
	}
}
