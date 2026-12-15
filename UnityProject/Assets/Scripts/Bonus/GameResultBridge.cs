using SimpleFramework;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 结算界面桥接器。
    ///
    /// 职责很单一：监听 <see cref="BubbleGameFlow.Settled"/>，收到结算后打开
    /// <c>GameResultUI</c>（框架 UIWindow，预制体 Assets/AssetRaw/UI/GameResultUI.prefab）。
    ///
    /// 为什么需要这个类：
    ///   BubbleGameFlow 在 Scripts/ 下，属于 HexBubble 玩法层，不应该依赖 GameLogic 的 UI 类；
    ///   而 GameResultUI 在 GameScripts/GameLogic/UI 下，需要用到框架的 UIModule。
    ///   所以中间放一个桥，让玩法层只管发事件，UI 层自己决定怎么展示。
    ///
    /// 挂载：和 BubbleGameFlow 放在同一个物体上，或者任意物体上手动指定 flow。
    ///
    /// 注意：只有在框架已启动（GameModule.InitializeCore 被调用过）的场景里才能正常弹窗。
    /// 如果只想在 SampleScene 里跑玩法、不启动框架，请把 autoOpenOnSettle 关掉，
    /// 或者在场景里另外放一个不依赖框架的简易提示。
    /// </summary>
    [DisallowMultipleComponent]
    public class GameResultBridge : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("留空则自动从场景里查找")]
        [SerializeField] private BubbleGameFlow gameFlow;

        [Tooltip("留空则自动从场景里查找")]
        [SerializeField] private LevelManager levelManager;

        [Header("行为")]
        [Tooltip("收到结算事件时自动打开 GameResultUI。关闭后需要手动调用 OpenResultUI()")]
        [SerializeField] private bool autoOpenOnSettle = true;

        [Tooltip("打开结算界面前是否暂停游戏时间。一般需要，避免结算时球还在飞")]
        [SerializeField] private bool pauseOnOpen = true;

        [Tooltip("关闭结算界面后是否恢复游戏时间。注意 LevelManager.RestartLevel() 不会恢复 timeScale，所以这里必须补上")]
        [SerializeField] private bool resumeOnClose = true;

        private void Awake()
        {
            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();

            if (levelManager == null)
                levelManager = FindObjectOfType<LevelManager>();
        }

        private void OnEnable()
        {
            if (gameFlow != null)
            {
                gameFlow.Settled += OnSettled;
                gameFlow.StateChanged += OnStateChanged;
                gameFlow.ReviveRequested += OnReviveRequested;
            }
        }

        private void OnDisable()
        {
            if (gameFlow != null)
            {
                gameFlow.Settled -= OnSettled;
                gameFlow.StateChanged -= OnStateChanged;
                gameFlow.ReviveRequested -= OnReviveRequested;
            }
        }

        private void OnStateChanged(BubbleGameState state)
        {
            // 重开时 BubbleGameFlow.ResetForRestart() 会把状态切回 Playing，
            // 这里补上 timeScale 恢复，否则重开后整个游戏是静止的。
            if (resumeOnClose && state == BubbleGameState.Playing)
                Time.timeScale = 1f;
        }

        private void OnReviveRequested(int remainingBalls)
        {
            if (!autoOpenOnSettle || GameModule.Driver == null)
            {
                gameFlow?.DeclineRevive();
                return;
            }

            if (pauseOnOpen)
                Time.timeScale = 0f;

            GameModule.UI.ShowUIAsync<GameLogic.ReviveAdUI>(remainingBalls);
        }

        private void OnSettled(BubbleGameSnapshot snapshot)
        {
            if (!autoOpenOnSettle)
                return;

            OpenResultUI(snapshot);
        }

        /// <summary>
        /// 手动打开结算界面。外部也可以直接调这个，不依赖事件。
        /// </summary>
        public void OpenResultUI(BubbleGameSnapshot snapshot)
        {
            // 框架没启动时 UIModule.Instance 会自动 new 一个，
            // 但此时没有 UIRoot、没有资源包，加载预制体必然失败并刷一堆报错，
            // 所以这里先判断一下，避免在纯玩法场景里误触发。
            //
            // 注意：GameModule.HasDriver 是 internal，Assembly-CSharp 访问不到，
            // 这里改用公开的 GameModule.Driver 属性做等价判断 —— 它同样是懒加载，
            // 拿到的实例引用本身无副作用。
            if (GameModule.Driver == null)
            {
                Debug.LogWarning(
                    "[GameResultBridge] 框架未启动（GameModule.InitializeCore 未调用），" +
                    "无法打开 GameResultUI。请在框架启动后的场景里使用结算界面。");
                return;
            }

            if (pauseOnOpen)
                Time.timeScale = 0f;

            GameModule.UI.ShowUIAsync<GameLogic.GameResultUI>(snapshot);
        }
    }
}
