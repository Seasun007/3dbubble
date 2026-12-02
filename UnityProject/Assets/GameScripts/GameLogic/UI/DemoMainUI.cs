using SimpleFramework;
using UnityEngine;
using UnityEngine.UI;

namespace GameLogic
{
    /// <summary>
    /// 框架内置最小验证主窗口示例（演示纯 C# UIWindow、节点前缀绑定、安全区适配、激励视频 SDK 与零 GC 事件通信）。
    /// 开始正式业务开发时可直接删除或替换。
    /// </summary>
    [Window(UILayer.UI, location: "DemoMainUI", fullScreen: true)]
    public class DemoMainUI : UIWindow
    {
        private const string EventRefreshCounter = "DemoMainUI.RefreshCounter";

        #region 脚本工具生成的代码

        private RectTransform _rectContent;
        private Text _textTitle;
        private Text _textInfo;
        private Button _btnOpenResDemo;
        private Button _btnTestAd;
        private Button _btnTestEvent;

        protected override void ScriptGenerator()
        {
            _rectContent = FindChildComponent<RectTransform>("m_rectContent");
            _textTitle = FindChildComponent<Text>("m_rectContent/m_textTitle");
            _textInfo = FindChildComponent<Text>("m_rectContent/m_textInfo");
            _btnOpenResDemo = FindChildComponent<Button>("m_rectContent/m_btnOpenResDemo");
            _btnTestAd = FindChildComponent<Button>("m_rectContent/m_btnTestAd");
            _btnTestEvent = FindChildComponent<Button>("m_rectContent/m_btnTestEvent");

            if (_btnOpenResDemo != null)
            {
                _btnOpenResDemo.onClick.RemoveAllListeners();
                _btnOpenResDemo.onClick.AddListener(OnClickOpenResDemoBtn);
            }
            if (_btnTestAd != null)
            {
                _btnTestAd.onClick.RemoveAllListeners();
                _btnTestAd.onClick.AddListener(OnClickTestAdBtn);
            }
            if (_btnTestEvent != null)
            {
                _btnTestEvent.onClick.RemoveAllListeners();
                _btnTestEvent.onClick.AddListener(OnClickTestEventBtn);
            }
        }

        #endregion

        private int _rewardCount;

        protected override void RegisterEvent()
        {
            // 使用 AddUIEvent 绑定事件，窗口关闭销毁时框架自动注销监听
            AddUIEvent<string>(EventRefreshCounter, OnStatusMessage);
        }

        protected override void OnCreate()
        {
            // 自动适配异形屏与微信小游戏右上角胶囊体高度
            ApplySafeArea(_rectContent);
            _rewardCount = GameModule.Save.GetInt("Demo_RewardCount", 0);
        }

        protected override void OnRefresh()
        {
            if (_textTitle != null)
            {
                _textTitle.text = "SimpleFramework Ready";
            }
            string srcLabel = GameModule.Resource.PlayMode == YooAsset.EPlayMode.EditorSimulateMode
                ? "EditorSimulate (免打AB)"
                : $"{GameModule.Resource.LoadSource} ({GameModule.Resource.PlayMode})";
            RefreshInfo($"当前项目: {GameModule.CurrentGameType} | 加载源: {srcLabel}\n累计测试发奖次数: {_rewardCount}");
        }

        private void OnClickOpenResDemoBtn()
        {
            GameModule.UI.ShowUIAsync<ResourceDemoUI>();
        }

        private void OnClickTestAdBtn()
        {
            GameModule.SDK.ShowVideoAdSafe(isCompleted =>
            {
                if (isCompleted)
                {
                    _rewardCount++;
                    GameModule.Save.SetInt("Demo_RewardCount", _rewardCount);
                    GameModule.Save.Save();
                    GameEvent.Send(EventRefreshCounter, $"激励视频完播发奖成功！累计次数: {_rewardCount}");
                }
            });
        }

        private void OnClickTestEventBtn()
        {
            GameModule.SDK.Vibrate(false);
            GameModule.Analytics.LogLevelStart(1);
            GameModule.Analytics.LogLevelSuccess(1, 3.5f, 0);
            GameEvent.Send(EventRefreshCounter, $"已触发零 GC 事件 & 模拟第 1 关通关打点 (frame={GameTime.frameCount})");
        }

        private void OnStatusMessage(string msg)
        {
            RefreshInfo(msg);
        }

        private void RefreshInfo(string status)
        {
            if (_textInfo != null) _textInfo.text = status;
        }
    }
}
