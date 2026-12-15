using System;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public enum BubbleGameState
    {
        Playing = 0,
        BonusRound = 1,
        Settled = 2,
        WaitingRevive = 3,
    }

    public enum BubbleGameResult
    {
        None = 0,
        Victory = 1,
        Defeat = 2,
    }

    /// <summary>
    /// 一局 Bubble 游戏的流程控制。
    ///
    /// 状态流转：
    ///   Playing --(球阵清空)--> BonusRound --(奖励球全部离场)--> Settled(胜利)
    ///   Playing --(球阵触底)--> Settled(失败)
    ///
    /// 说明：按当前需求，清空即胜，奖励球掉落只是演出，
    /// 所以 BonusRound 阶段不会翻转胜负，只影响结算展示。
    /// </summary>
    public class BubbleGameFlow : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private BallGrid grid;
        [SerializeField] private BallLauncher launcher;
        [SerializeField] private BallDetachManager detachManager;
        [SerializeField] private BonusBallManager bonusManager;
        [SerializeField] private HexGridLayout layout;

        [Header("触底判定")]
        [Tooltip("球阵最靠前一行到发射口的距离小于该值时判定失败")]
        [SerializeField, Min(0f)] private float dangerDistance = 1.0f;

        [Tooltip("开启后，每次球阵后移都会检查一次触底")]
        [SerializeField] private bool enableDefeatCheck = true;

        [Header("节奏")]
        [Tooltip("球阵清空后延迟多久开始奖励球演出")]
        [SerializeField, Min(0f)] private float clearToBonusDelay = 0.35f;

        /// <summary>主菜单是否正在展示（打开时拦截局内瞄准发射与胜负轮询，避免背后误操作）。</summary>
        public static bool IsInMainMenu { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            IsInMainMenu = false;
        }

        [Header("复活续命")]
        [Tooltip("每局弹药耗尽时最多允许看广告复活 +5 发的次数")]
        [SerializeField, Range(0, 5)] private int maxRevivesPerRun = 2;

        private int revivesUsedThisRun;

        /// <summary>本局剩余可复活次数。</summary>
        public int RemainingReviveChances => Mathf.Max(0, maxRevivesPerRun - revivesUsedThisRun);

        /// <summary>弹药耗尽且本局还有复活次数时触发，参数为当前剩余普通球数。</summary>
        public event Action<int> ReviveRequested;

        public BubbleGameState State { get; private set; } = BubbleGameState.Playing;
        public BubbleGameResult Result { get; private set; } = BubbleGameResult.None;

        /// <summary>
        /// 统一切换状态，保证 StateChanged 一定会发出。
        /// 不要直接赋值 State。
        /// </summary>
        private void SetState(BubbleGameState next)
        {
            if (State == next)
                return;

            State = next;
            StateChanged?.Invoke(next);
        }

        /// <summary>本局已消除的普通球数量。</summary>
        public int ClearedCount { get; private set; }

        /// <summary>本局消除得分（普通球）。</summary>
        public int ClearScore { get; private set; }

        /// <summary>奖励球得分。</summary>
        public int BonusScore { get; private set; }

        /// <summary>收集到的奖励球数量。</summary>
        public int BonusCollected { get; private set; }

        public int TotalScore => ClearScore + BonusScore;

        /// <summary>剩余弹药，供 HUD 显示。</summary>
        public int RemainingShots =>
            launcher != null ? launcher.RemainingShots : 0;

        /// <summary>球阵中剩余普通球数量（不含奖励球，O(1) 读取缓存）。</summary>
        public int RemainingBalls =>
            grid != null ? grid.NormalBallCount : 0;

        /// <summary>球阵中剩余奖励球数量。</summary>
        public int RemainingBonusBalls =>
            bonusManager != null ? bonusManager.RemainingBonusBallCount : 0;

        /// <summary>普通球消除一个的基础分。</summary>
        [SerializeField, Min(0)] private int scorePerBall = 5;

        /// <summary>同色连锁每多一球的额外系数（温和递进，避免分数膨胀）。</summary>
        [SerializeField, Min(1f)] private float comboMultiplier = 1.1f;

        /// <summary>悬空掉落球相对基础分的倍率。</summary>
        [SerializeField, Min(0f)] private float floatingScoreMultiplier = 1f;

        /// <summary>结算完成事件，参数为本局结果快照。</summary>
        public event Action<BubbleGameSnapshot> Settled;

        /// <summary>状态切换事件，供 HUD 做提示。</summary>
        public event Action<BubbleGameState> StateChanged;

        private bool bonusTriggered;

        /// <summary>
        /// 关卡是否已经摆好球。
        ///
        /// LevelManager 在 Start() 里加载关卡，而本组件的 Update() 可能在同一帧
        /// 更早执行，此时 BallGrid 的 cells 还是 null，CountBallsWhereNot 会返回 0，
        /// 会被误判成「球阵已清空」而直接结算胜利。
        /// 所以必须先确认球阵里有球，才允许进入胜负判定。
        /// </summary>
        private bool levelReady;

        private void Awake()
        {
            if (grid == null) grid = FindObjectOfType<BallGrid>();
            if (launcher == null) launcher = FindObjectOfType<BallLauncher>();
            if (detachManager == null) detachManager = FindObjectOfType<BallDetachManager>();
            if (bonusManager == null) bonusManager = FindObjectOfType<BonusBallManager>();
            if (layout == null) layout = FindObjectOfType<HexGridLayout>();
        }

        private void OnEnable()
        {
            if (bonusManager != null)
                bonusManager.BonusRoundFinished += OnBonusRoundFinished;
        }

        private void OnDisable()
        {
            if (bonusManager != null)
                bonusManager.BonusRoundFinished -= OnBonusRoundFinished;
        }

        private void Update()
        {
            if (IsInMainMenu)
                return;

            if (State != BubbleGameState.Playing)
                return;

            // 关卡还没摆好球时不判定胜负，否则会在第一帧就误判「已清空」
            if (!levelReady)
            {
                if (grid == null)
                    return;

                if (grid.TotalBallCount <= 0)
                    return;

                levelReady = true;
            }

            // 优先判定清空胜利，避免同帧被触底/弹药误判覆盖
            CheckClear();
            if (State != BubbleGameState.Playing)
                return;

            if (enableDefeatCheck)
                CheckDefeat();

            if (State != BubbleGameState.Playing)
                return;

            CheckOutOfAmmo();
        }

        /// <summary>
        /// 弹药耗尽且场上还有普通球，判失败。
        /// 没有这个判定，玩家会在没子弹时无限等待。
        ///
        /// 只看普通球：奖励球可以留给清空后的掉落演出，不该因此判负。
        /// </summary>
        private void CheckOutOfAmmo()
        {
            if (bonusTriggered || launcher == null || grid == null)
                return;

            if (launcher.HasAmmo)
                return;

            if (grid.NormalBallCount <= 0)
                return;

            // 等最后一发飞行的球处理完再判，避免误杀
            if (launcher.IsRoundResolving)
                return;

            if (detachManager != null && detachManager.HasActiveFalls)
                return;

            // 若本局还有复活次数且有 UI 监听者，先弹出「看广告 +5 发复活」窗，玩家放弃再判失败
            if (revivesUsedThisRun < maxRevivesPerRun && ReviveRequested != null)
            {
                SetState(BubbleGameState.WaitingRevive);
                ReviveRequested.Invoke(grid.NormalBallCount);
                return;
            }

            Settle(BubbleGameResult.Defeat);
        }

        /// <summary>玩家看完激励广告确认复活：补充弹药并恢复 Playing。</summary>
        public void CompleteRevive(int extraShots = 5)
        {
            if (State != BubbleGameState.WaitingRevive)
                return;

            revivesUsedThisRun++;
            if (launcher != null)
                launcher.AddExtraShotsAndResume(extraShots);

            SetState(BubbleGameState.Playing);
        }

        /// <summary>玩家放弃复活：立即进入失败结算。</summary>
        public void DeclineRevive()
        {
            if (State != BubbleGameState.WaitingRevive)
                return;

            Settle(BubbleGameResult.Defeat);
        }

        /// <summary>
        /// 球阵触底判定：最靠前（行号最大、最靠近发射口）的「普通球」
        /// 如果逼近发射口，判失败。
        ///
        /// 只统计普通球：奖励球固定在最上面几行，本来就不会触底，
        /// 但把它排除掉可以避免任何意外情况下的误判。
        /// </summary>
        private void CheckDefeat()
        {
            if (grid == null || launcher == null || layout == null)
                return;

            if (grid.RowCount <= 0)
                return;

            // 球阵正在前后移动动画、或回合/掉落结算中不判触底，避免后移首帧误判
            if (grid.IsShifting || launcher.IsRoundResolving)
                return;

            if (detachManager != null && detachManager.HasActiveFalls)
                return;

            int frontRow = FindFrontNormalRow();

            if (frontRow < 0)
                return;

            // 使用逻辑目标布局位置而非动画临时位置，彻底避免后移缓动期间距离误判
            Vector3 frontRowPos = grid.GetTargetWorldPosition(
                new GridPosition(frontRow, 0), 0);

            Vector3 muzzlePos = launcher.GetLaunchWorldPosition();

            // 沿棋盘前向方向计算垂直距离，避免第 0 列横向偏移导致误判/漏判
            Vector3 forwardDir = layout.ForwardDirection;
            if (forwardDir.sqrMagnitude < 0.0001f)
                forwardDir = Vector3.down;
            else
                forwardDir.Normalize();

            float forwardDist = Vector3.Dot(muzzlePos - frontRowPos, forwardDir);

            if (forwardDist <= dangerDistance)
                Settle(BubbleGameResult.Defeat);
        }

        /// <summary>
        /// 找到最靠前（行号最大）的普通球所在行。
        /// 没有普通球时返回 -1。
        /// </summary>
        private int FindFrontNormalRow()
        {
            for (int r = grid.RowCount - 1; r >= 0; r--)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    BallView ball = grid.GetBall(new GridPosition(r, c));

                    if (ball == null)
                        continue;

                    if (IsBonusBall(ball))
                        continue;

                    return r;
                }
            }

            return -1;
        }

        /// <summary>
        /// 清空判定：所有「普通球」都消失。
        ///
        /// 注意：奖励球也是球阵的一部分（固定在最上面几行），
        /// 所以不能直接用 CountBalls()，否则永远清不空。
        /// 这里排除奖励球，只看普通球是否清零。
        /// </summary>
        private void CheckClear()
        {
            if (bonusTriggered)
                return;

            if (grid == null)
                return;

            int normalRemaining = grid.NormalBallCount;

            if (normalRemaining > 0)
                return;

            // 等掉落动画播完，避免刚清空就弹结算
            if (detachManager != null && detachManager.HasActiveFalls)
                return;

            bonusTriggered = true;

            if (bonusManager != null)
            {
                SetState(BubbleGameState.BonusRound);
                Invoke(nameof(StartBonusRound), clearToBonusDelay);
            }
            else
            {
                // 没接奖励球系统也要能正常结算
                Settle(BubbleGameResult.Victory);
            }
        }

        /// <summary>
        /// 判断某个球是否属于奖励球。
        /// 颜色索引为 BonusColorIndex(-1) 的球一定是奖励球，
        /// 这样即使 BonusBallManager 还没初始化也能正确排除。
        /// </summary>
        private bool IsBonusBall(BallView ball)
        {
            if (ball == null)
                return false;

            if (ball.ColorType == BonusBallManager.BonusColorIndex)
                return true;

            return bonusManager != null && bonusManager.IsBonusBall(ball);
        }

        private void StartBonusRound()
        {
            if (State != BubbleGameState.BonusRound)
                return;

            bonusManager.PlayBonusRound();
        }

        private void OnBonusRoundFinished()
        {
            if (bonusManager != null)
            {
                BonusScore = bonusManager.CollectedScore;
                BonusCollected = bonusManager.CollectedCount;
            }

            Settle(BubbleGameResult.Victory);
        }

        /// <summary>
        /// 结算。
        /// </summary>
        public void Settle(BubbleGameResult result)
        {
            if (State == BubbleGameState.Settled)
                return;

            // 先写 Result 再发 StateChanged，确保监听者在回调中读到的是最终胜负结果
            Result = result;
            if (result == BubbleGameResult.Victory)
                LevelAssistSystem.RecordVictory(LevelManager.GetActiveLevelNumber());
            else if (result == BubbleGameResult.Defeat)
                LevelAssistSystem.RecordFailure(LevelManager.GetActiveLevelNumber());

            SetState(BubbleGameState.Settled);

            var snapshot = new BubbleGameSnapshot
            {
                Result = result,
                ClearScore = ClearScore,
                BonusScore = BonusScore,
                TotalScore = TotalScore,
                ClearedCount = ClearedCount,
                BonusCollected = BonusCollected,
            };

            Debug.Log(
                $"[BubbleGameFlow] 结算：{result}，" +
                $"普通分={ClearScore}，奖励分={BonusScore}，" +
                $"总分={TotalScore}");

            Settled?.Invoke(snapshot);
        }

        /// <summary>
        /// 普通球被消除时调用，用于计分。
        /// 由 BallMatchManager 在消除成功时回调。
        /// </summary>
        public void ReportClear(int ballCount)
        {
            if (State == BubbleGameState.Settled || ballCount <= 0)
                return;

            ClearedCount += ballCount;

            // 限制连击指数上限（最多 6 级 ≈ 1.77 倍），避免大团消除分数爆炸
            int cappedBonusSteps = Mathf.Min(6, Mathf.Max(0, ballCount - 3));
            float combo = Mathf.Pow(comboMultiplier, cappedBonusSteps);

            ClearScore += Mathf.RoundToInt(scorePerBall * ballCount * combo);
        }

        /// <summary>
        /// 失去支撑的悬空普通球掉落时调用，计入总消除球数并给予掉落加分。
        /// </summary>
        public void ReportFloatingClear(int floatingCount)
        {
            if (State == BubbleGameState.Settled || floatingCount <= 0)
                return;

            ClearedCount += floatingCount;
            ClearScore += Mathf.RoundToInt(scorePerBall * floatingScoreMultiplier * floatingCount);
        }

        /// <summary>
        /// 重开一局时重置全部状态。
        /// </summary>
        public void ResetForRestart()
        {
            CancelInvoke();

            SetState(BubbleGameState.Playing);
            Result = BubbleGameResult.None;

            ClearedCount = 0;
            ClearScore = 0;
            BonusScore = 0;
            BonusCollected = 0;

            bonusTriggered = false;
            revivesUsedThisRun = 0;

            // 重开后球阵会被清空再重新摆，必须重新等待「有球」才恢复判定，
            // 否则清空瞬间会立刻被判成胜利。
            levelReady = false;

            if (bonusManager != null)
                bonusManager.ResetForRestart();
        }
    }

    /// <summary>结算数据快照，供 UI 读取。</summary>
    [Serializable]
    public struct BubbleGameSnapshot
    {
        public BubbleGameResult Result;
        public int ClearScore;
        public int BonusScore;
        public int TotalScore;
        public int ClearedCount;
        public int BonusCollected;
    }
}
