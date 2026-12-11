using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 奖励球系统。
    ///
    /// 两件事，互相独立：
    /// 1. 【布局】关卡加载后，在球阵最上面（行 0 一侧，最远离发射口 = 视觉上的最后面）
    ///    插入 N 行金色奖励球，已有球整体下移。数量由 rowCount / columnsPerRow 控制。
    /// 2. 【演出】普通球清空后，让残留的奖励球一起掉落，然后交给 BubbleGameFlow 结算。
    ///
    /// 奖励球不参与同色匹配，只当墙壁用：
    /// - 可以挡球、反弹（BallView 本身有碰撞体与刚体）
    /// - 会挡住瞄准线（TrajectoryPredictor 走物理射线检测）
    /// 因此 BallMatchManager 的 BFS 与 ColorAttachSystem 都会跳过它，
    /// 详见 IsBonusBall / BallMatchManager 里的排除逻辑。
    /// </summary>
    public class BonusBallManager : MonoBehaviour
    {
        public static BonusBallManager Instance { get; private set; }

        /// <summary>
        /// 奖励球专用的颜色索引。
        ///
        /// 用 -1（BallView.ColorType 的默认「无颜色」值）可以保证它
        /// 永远不会和任何正常颜色（0..N）相等，因此天然不参与同色匹配。
        /// 外观完全由 bonusMaterial 决定。
        /// </summary>
        public const int BonusColorIndex = -1;

        [Header("引用")]
        [SerializeField] private BallGrid grid;
        [SerializeField] private BallPool pool;

        [Header("奖励球外观")]
        [Tooltip("统一使用这一个材质，默认 Marble_Gold")]
        [SerializeField] private Material bonusMaterial;

        [Header("生成规则")]
        [SerializeField] private BonusBallSettings settings = new BonusBallSettings();

        [Header("清空后的掉落演出")]
        [Tooltip("球阵清空后，是否让奖励球一起掉落")]
        [SerializeField] private bool playDropShow = true;

        [Tooltip("掉落初始向下速度")]
        [SerializeField, Min(0f)] private float downwardSpeed = 1.2f;

        [Tooltip("掉出视野后被判定为结束，等待该时长再抛出完成事件")]
        [SerializeField, Min(0f)] private float settleDelay = 0.6f;

        [Tooltip("掉出该 Y 值（世界坐标）后判定为已消失")]
        [SerializeField] private float despawnY = -12f;

        [Header("分值")]
        [Tooltip("每个奖励球的分值")]
        [SerializeField] private int scorePerBonusBall = 150;

        // 本次生成的全部奖励球
        private readonly List<BallView> bonusBalls =
            new List<BallView>();

        // 已结算的奖励球，用于防重复统计
        private readonly HashSet<BallView> resolvedBalls =
            new HashSet<BallView>();

        private int pendingCount;
        private bool isPlaying;
        private Coroutine settleRoutine;

        /// <summary>当前是否正在播放奖励球掉落演出。</summary>
        public bool IsPlaying => isPlaying;

        /// <summary>本局已消除的奖励球数量。</summary>
        public int CollectedCount { get; private set; }

        /// <summary>本局奖励球得分。</summary>
        public int CollectedScore { get; private set; }

        /// <summary>奖励球演出结束。</summary>
        public event Action BonusRoundFinished;

        private void Awake()
        {
            Instance = this;

            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (pool == null)
                pool = FindObjectOfType<BallPool>();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        #region 布局：在球阵顶部插入奖励行

        /// <summary>
        /// 关卡加载完成后调用，在球阵最上面（行 0 一侧）插入奖励行。
        /// 由 LevelManager 在摆完普通球之后调用。
        /// </summary>
        public void AppendBonusRows()
        {
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (pool == null)
                pool = FindObjectOfType<BallPool>();

            if (grid == null || pool == null)
            {
                Debug.LogWarning(
                    "[BonusBallManager] 缺少 BallGrid 或 BallPool，跳过奖励行生成。");

                return;
            }

            if (settings == null || settings.rowCount <= 0)
                return;

            int columnCount = grid.ColumnCount;

            if (columnCount <= 0)
                return;

            // 在顶部（行 0 之前）插入空行，已有球整体下移，奖励球占最上面几行。
            // 行 0 = 球阵最上方 = 视觉上的「最后面」，最远离发射口。
            grid.PrependEmptyRows(settings.rowCount);

            int spawned = 0;

            for (int i = 0; i < settings.rowCount; i++)
            {
                int row = i;

                if (row >= grid.RowCount)
                    break;

                int width = settings.GetRowWidth(columnCount);

                if (width <= 0)
                    continue;

                // 居中铺开，避免总是贴着左边
                int offset = Mathf.Max(0, (columnCount - width) / 2);

                for (int c = 0; c < width; c++)
                {
                    int col = offset + c;

                    if (col >= columnCount)
                        break;

                    GridPosition pos = new GridPosition(row, col);

                    if (!grid.IsEmpty(pos))
                        continue;

                    // 奖励球使用专用的「无颜色」索引，不参与同色匹配。
                    // 外观统一用金色材质区分。
                    BallView ball = pool.Get(BonusColorIndex);

                    if (ball == null)
                        continue;

                    ApplyBonusLook(ball);

                    if (grid.TryPlaceBall(ball, pos))
                    {
                        bonusBalls.Add(ball);
                        spawned++;
                    }
                    else
                    {
                        pool.Release(ball);
                    }
                }
            }

            Debug.Log(
                $"[BonusBallManager] 已在顶部插入 {settings.rowCount} 行奖励球，" +
                $"实际生成 {spawned} 个（占行 0..{settings.rowCount - 1}）。");
        }

        /// <summary>
        /// 把普通球改成奖励球外观。
        /// 只换材质，颜色索引已经是 BonusColorIndex(-1)，天然不参与同色消除。
        /// </summary>
        private void ApplyBonusLook(BallView ball)
        {
            if (bonusMaterial == null)
            {
                Debug.LogWarning(
                    "[BonusBallManager] 未指定奖励球材质，奖励球将与普通球外观一致。");

                return;
            }

            Renderer renderer = ball.GetComponentInChildren<Renderer>();

            if (renderer != null)
                renderer.sharedMaterial = bonusMaterial;
        }

        #endregion

        #region 演出：清空后掉落

        /// <summary>
        /// 球阵清空后播放掉落演出。
        /// </summary>
        public void PlayBonusRound()
        {
            if (isPlaying)
                return;

            if (!playDropShow)
            {
                BonusRoundFinished?.Invoke();
                return;
            }

            // 收集当前还在网格里的奖励球
            List<BallView> alive = new List<BallView>();

            for (int i = 0; i < bonusBalls.Count; i++)
            {
                BallView ball = bonusBalls[i];

                if (ball == null || ball.IsReleased)
                    continue;

                alive.Add(ball);
            }

            if (alive.Count == 0)
            {
                // 奖励球已经被消除完了，直接结算
                BonusRoundFinished?.Invoke();
                return;
            }

            isPlaying = true;
            pendingCount = alive.Count;

            for (int i = 0; i < alive.Count; i++)
                StartCoroutine(DropOne(alive[i]));

            if (settleRoutine != null)
                StopCoroutine(settleRoutine);

            settleRoutine = StartCoroutine(SettleRoutine());
        }

        private IEnumerator DropOne(BallView ball)
        {
            if (ball == null || ball.IsReleased)
                yield break;

            // 从网格中摘出来，避免球阵移动逻辑继续拖它
            if (ball.HasGridPosition && grid != null)
                grid.RemoveBall(ball);

            ball.transform.SetParent(null, true);

            Rigidbody body = ball.Body;

            if (body != null)
            {
                body.isKinematic = false;
                body.useGravity = true;
                body.detectCollisions = true;
                body.velocity = Vector3.down * downwardSpeed;
            }

            Collider col = ball.GetComponent<Collider>();

            if (col != null)
                col.enabled = true;

            // 等它掉出视野
            while (ball != null && ball.transform.position.y > despawnY)
                yield return null;

            if (ball != null)
            {
                resolvedBalls.Add(ball);

                if (!ball.IsReleased && pool != null)
                    pool.Release(ball);
            }

            pendingCount = Mathf.Max(0, pendingCount - 1);
        }

        private IEnumerator SettleRoutine()
        {
            float timeout = 12f;
            float elapsed = 0f;

            while (pendingCount > 0 && elapsed < timeout)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (settleDelay > 0f)
                yield return new WaitForSeconds(settleDelay);

            isPlaying = false;
            settleRoutine = null;

            Debug.Log(
                $"[BonusBallManager] 奖励球演出结束，已消除 {CollectedCount} 个，" +
                $"得分 {CollectedScore}。");

            BonusRoundFinished?.Invoke();
        }

        #endregion

        #region 统计

        /// <summary>
        /// 奖励球被消除时调用，由 BallMatchManager 转发。
        /// </summary>
        public void ReportBonusCleared(BallView ball)
        {
            if (ball == null || bonusBalls.Count == 0)
                return;

            if (!bonusBalls.Contains(ball))
                return;

            if (!resolvedBalls.Add(ball))
                return;

            CollectedCount++;
            CollectedScore += scorePerBonusBall;
        }

        /// <summary>这个球是不是奖励球。</summary>
        public bool IsBonusBall(BallView ball)
        {
            return ball != null && bonusBalls.Contains(ball);
        }

        /// <summary>
        /// 球阵里还剩下多少个奖励球。
        /// 供 BubbleGameFlow 区分「普通球清空」与「奖励球清空」。
        /// </summary>
        public int RemainingBonusBallCount
        {
            get
            {
                int count = 0;

                for (int i = 0; i < bonusBalls.Count; i++)
                {
                    BallView ball = bonusBalls[i];

                    if (ball == null || ball.IsReleased)
                        continue;

                    if (ball.HasGridPosition)
                        count++;
                }

                return count;
            }
        }

        #endregion

        /// <summary>
        /// 重开关卡时清理。
        /// </summary>
        public void ResetForRestart()
        {
            StopAllCoroutines();

            settleRoutine = null;
            isPlaying = false;
            pendingCount = 0;

            CollectedCount = 0;
            CollectedScore = 0;

            // 奖励球本身由 BallGrid.ClearBalls 统一回收，
            // 这里只清空引用，避免持有已回收对象。
            bonusBalls.Clear();
            resolvedBalls.Clear();
        }
    }
}
