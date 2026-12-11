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
		private Text _textInfo;
		private Button _btnOpenGame;
		private Button _btnExitGame;
		private Button _btnSettings;
		private Button _btnxiaochenxu;
		private Button _btnfengxing;
		private Button _btnqiandao;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textInfo = FindChildComponent<Text>("m_rectContent/m_textInfo");
			_btnOpenGame = FindChildComponent<Button>("m_rectContent/m_btnOpenGame");
			_btnExitGame = FindChildComponent<Button>("m_rectContent/m_btnExitGame");
			_btnSettings = FindChildComponent<Button>("m_btnSettings");
			_btnxiaochenxu = FindChildComponent<Button>("Xiaochenxu/m_btnxiaochenxu");
			_btnfengxing = FindChildComponent<Button>("Fengxiang/m_btnfengxing");
			_btnqiandao = FindChildComponent<Button>("qiandao/m_btnqiandao");
			_btnOpenGame.onClick.RemoveAllListeners();
			_btnOpenGame.onClick.AddListener(OnClickOpenGameBtn);
			_btnExitGame.onClick.RemoveAllListeners();
			_btnExitGame.onClick.AddListener(OnClickExitGameBtn);
			_btnSettings.onClick.RemoveAllListeners();
			_btnSettings.onClick.AddListener(OnClickSettingsBtn);
			_btnxiaochenxu.onClick.RemoveAllListeners();
			_btnxiaochenxu.onClick.AddListener(OnClickxiaochenxuBtn);
			_btnfengxing.onClick.RemoveAllListeners();
			_btnfengxing.onClick.AddListener(OnClickfengxingBtn);
			_btnqiandao.onClick.RemoveAllListeners();
			_btnqiandao.onClick.AddListener(OnClickqiandaoBtn);
		}

		#endregion

		#region 事件回调
		private void OnClickOpenGameBtn()
		{   // 获取关卡管理器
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
			Debug.Log($"[GamePlayUI] ScriptGenerator 被调用，帧:{Time.frameCount}");
			// 打开游戏过程 UI
			await GameModule.UI.ShowUIAsyncAwait<GamePlayUI>();

			// 关闭主菜单
			Close();
		}
		private void OnClickExitGameBtn()
		{
			Application.Quit();
		}
		private void OnClickSettingsBtn()
		{
		}
		private void OnClickxiaochenxuBtn()
		{
			GameModule.UI.ShowUI<XiaochenxuGameUI>(); 
		}
		private void OnClickfengxingBtn()
		{
		}
		private void OnClickqiandaoBtn()
		{
		}
		#endregion
	}
}
