using UnityEngine;
using UnityEngine.UI;
using SimpleFramework;
using HexBubble;
namespace GameLogic
{
	[Window(UILayer.UI, location: "GamePlayUI")]
	public class GamePlayUI : UIWindow
	{
		#region 脚本工具生成的代码

		private RectTransform _rectContent;
		private Text _textTitle;
		private Button _btnHomes;
		private Text _textScore;
		private Text _textBalls;

		protected override void ScriptGenerator()
		{
			_rectContent = FindChildComponent<RectTransform>("m_rectContent");
			_textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
			_btnHomes = FindChildComponent<Button>("m_rectContent/m_btnHomes");
			_textScore = FindChildComponent<Text>("m_rectContent/m_textScore");
			_textBalls = FindChildComponent<Text>("m_rectContent/m_textBalls");
			_btnHomes.onClick.RemoveAllListeners();
			_btnHomes.onClick.AddListener(OnClickHomesBtn);
		}

		#endregion
		#region 局内数值显示

		// 负责每帧刷新的驱动器。
		// 注意：UIModule 是通过 SingletonSystem.Retain 自动注册到 UpdateDriver 的，
		// 理论上 UIBase.OnUpdate 会被调用；但这里仍然用独立 MonoBehaviour 驱动，
		// 好处是刷新逻辑与窗口生命周期解耦，也方便在无框架环境复用。
		private HudTextDriver _hudDriver;

		protected override void OnCreate()
		{
			// panel 是 UIWindow 持有的根节点，挂上去随窗口销毁一起释放
			if (gameObject == null)
				return;

			_hudDriver = gameObject.GetComponent<HudTextDriver>();

			if (_hudDriver == null)
				_hudDriver = gameObject.AddComponent<HudTextDriver>();

			_hudDriver.Bind(_textTitle, _textScore, _textBalls);
		}

		#endregion
		#region 事件回调
		private void OnClickHomesBtn()
		{

			Time.timeScale = 0f;
			GameModule.UI.ShowUIAsync<ResourceGameUI>();
		}
		#endregion
	}
	/// <summary>
	/// 把「分数 / 剩余球 / 剩余发射球」实时写到三个 Text 上。
	///
	/// 单独成类的原因：UIWindow 是纯 C# 类，没有 MonoBehaviour 的 Update 钩子，
	/// 这里用一个挂在 panel 上的组件自己轮询，逻辑简单且不依赖框架的更新链。
	///
	/// 数据来源：
	///   分数、剩余球  ← BubbleGameFlow（TotalScore / RemainingBalls）
	///   剩余发射球    ← BallLauncher（RemainingShots）
	/// 两者都可能在窗口打开后才生成，所以每帧都做一次懒查找。
	/// </summary>
	public class HudTextDriver : MonoBehaviour
	{
		private Text _textShots;
		private Text _textScore;
		private Text _textBalls;

		private BallLauncher _launcher;
		private BubbleGameFlow _flow;

		// 缓存上一次的值，避免每帧重设 text 触发 UI 重建
		private int _lastShots = int.MinValue;
		private int _lastScore = int.MinValue;
		private int _lastBalls = int.MinValue;

		public void Bind(Text textShots, Text textScore, Text textBalls)
		{
			_textShots = textShots;
			_textScore = textScore;
			_textBalls = textBalls;

			_lastShots = int.MinValue;
			_lastScore = int.MinValue;
			_lastBalls = int.MinValue;

			Refresh();
		}

		private void Update()
		{
			Refresh();
		}

		private void Refresh()
		{
			RefreshShots();
			RefreshScoreAndBalls();
		}

		private void RefreshShots()
		{
			if (_textShots == null)
				return;

			// 发射器可能在窗口打开后才生成，所以要持续尝试查找
			if (_launcher == null)
				_launcher = FindObjectOfType<BallLauncher>();

			if (_launcher == null)
			{
				if (_lastShots != -1)
				{
					_lastShots = -1;
					_textShots.text = "--";
				}

				return;
			}

			int shots = _launcher.RemainingShots;

			if (shots == _lastShots)
				return;

			_lastShots = shots;
			_textShots.text = $"{shots}";
		}

		private void RefreshScoreAndBalls()
		{
			if (_textScore == null && _textBalls == null)
				return;

			if (_flow == null)
				_flow = FindObjectOfType<BubbleGameFlow>();

			if (_flow == null)
			{
				if (_lastScore != -1)
				{
					_lastScore = -1;
					_lastBalls = -1;

					if (_textScore != null) _textScore.text = "分数 --";
					if (_textBalls != null) _textBalls.text = "剩余球 --";
				}

				return;
			}

			int score = _flow.TotalScore;

			if (score != _lastScore)
			{
				_lastScore = score;

				if (_textScore != null)
					_textScore.text = $"分数 {score}";
			}

			int balls = _flow.RemainingBalls;

			if (balls != _lastBalls)
			{
				_lastBalls = balls;

				if (_textBalls != null)
					_textBalls.text = $"剩余球 {balls}";
			}
		}
	}
}
