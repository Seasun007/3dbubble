
using UnityEngine;
using System.Collections;
using System.Collections.Generic;

namespace HexBubble
{
    public class BallLauncher : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform muzzle;
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private BallMatchManager matchManager;
        [SerializeField] private BallPool pool;
        [SerializeField] private BallGrid grid;
        [SerializeField] private BallDetachManager detachManager;

        [Header("Color Selection")]
        [Tooltip("按球阵中剩余球色占比加权抽取发射球，避免发出场上没有的球色")]
        [SerializeField] private bool useWeightedColor = true;

        [Tooltip("优先只从当前前排/缝隙外露、可直接命中的普通球中抽取颜色，避免抽到深埋在后排的异色")]
        [SerializeField] private bool prioritizeExposedFrontColors = true;

        [Tooltip("加权抽取时给每种剩余颜色保底的最小权重，防止稀有颜色永远抽不到")]
        [SerializeField, Min(0.01f)] private float minColorWeight = 0.6f;

        [Tooltip("关闭加权抽取时使用的颜色总数")]
        [SerializeField, Min(1)] private int totalColors = 6;

        [Header("Projectile Settings")]
        [SerializeField] private float projectileSpeed = 15f;
        [SerializeField] private float projectileRadius = 0.4f;
        [SerializeField] private LayerMask ballLayers;
        [SerializeField] private float minX = -4f;
        [SerializeField] private float maxX = 4f;
        [SerializeField] private int maxWallBounceCount = 3;
        [SerializeField, Min(20f)] private float maxTravelDistance = 450f;

        public float WallMinX => minX;
        public float WallMaxX => maxX;
        public int MaxWallBounceCount => maxWallBounceCount;
        public LayerMask BallLayers => ballLayers;
        public float MaxTravelDistance => maxTravelDistance;

        [Header("Ammo")]
        [SerializeField] private int initialShotCount = 20;

        [Tooltip("开启后，在关卡加载时根据当前球阵普通球数与连通簇自动匹配可发射球数（若 JSON 中显式填了 shotCount > 0 则优先用 JSON）")]
        [SerializeField] private bool autoMatchLevelShotCount = true;

        [Tooltip("自动弹药松紧倍率（<1 更极限，>1 更宽裕；路线 A 默认 0.86 精准卡在差 3~5 发复活黄金区间）")]
        [SerializeField, Range(0.4f, 2.0f)] private float autoShotDifficultyMultiplier = 0.86f;

        [Tooltip("自动计算的最少发射球保底数")]
        [SerializeField, Min(1)] private int minAutoShotCount = 10;

        [Tooltip("额外预留容错发射球数")]
        [SerializeField, Min(0)] private int extraAutoShotBuffer = 2;

        [Tooltip("第 2 关起从全盘剩余颜色抽球的概率（不再 100% 只送前排最好打的颜色，提升策略感与道具价值）")]
        [SerializeField, Range(0f, 0.5f)] private float lateLevelFullBoardColorChance = 0.22f;

        [Header("Queue Visual Settings")]
        [Tooltip("主球的缩放大小")]
        [SerializeField] private float mainBallScale = 1.0f;

        [Tooltip("备选球的缩放大小")]
        [SerializeField] private float backupBallScale = 0.5f;

        [Tooltip("备选球相对于炮口的位置偏移")]
        [SerializeField]
        private Vector3 backupBallOffset =
            new Vector3(0.8f, -0.5f, 0f);

        [Header("Queue Animation")]
        [Tooltip("球切换动画持续时间")]
        [SerializeField, Min(0.01f)]
        private float queueAnimationDuration = 0.3f;

        [Tooltip("圆弧高度倍率")]
        [SerializeField, Min(0f)]
        private float queueArcHeightMultiplier = 0.25f;

        [Tooltip("圆弧运动方向，默认世界向上")]
        [SerializeField]
        private Vector3 queueArcDirection = Vector3.up;

        [Header("Launch Position")]
        [SerializeField] private float launchHeightOffset = 0.5f;

        [Header("Launch Feedback")]
        [SerializeField, Min(0f)] private float launchRecoilDistance = 0.16f;
        [SerializeField, Min(0.01f)] private float launchRecoilDuration = 0.15f;

        [Header("Safety Sync")]
        [Tooltip("掉落球尚未离开球阵区域或球阵正在前移对齐时，暂缓发射下一球，避免球阵移动与掉落/发射冲突")]
        [SerializeField] private bool waitGridClearBeforeShoot = true;

        [Header("Prop Settings")]
        [Tooltip("彩虹球开启后，主发射球每隔多少秒自动切换一次颜色")]
        [SerializeField, Range(0.15f, 1.5f)] private float rainbowColorCycleInterval = 0.45f;

        [Tooltip("追踪球飞行速度倍率")]
        [SerializeField, Min(1f)] private float homingSpeedMultiplier = 1.25f;

        private PropType activeProp = PropType.None;
        private float rainbowCycleTimer;
        private int rainbowCycleIndex;
        private int rainbowOriginalColor = -1;
        private readonly List<int> rainbowCandidateColors = new List<int>(8);

        public PropType ActiveProp => activeProp;
        public event System.Action<PropType> ActivePropChanged;
        public event System.Action ShotFired;
        public event System.Action QueueSwapped;

        private int remainingShots;
        private int activeLevelShotCount;
        private float activeAssistColorExponent = 1f;
        private bool ready = true;
        private bool isAnimatingQueue;
        private bool queueInitialized;
        private Camera mainCamera;

        private Vector3 muzzleRestLocalPos;
        private bool hasMuzzleRestPos;
        private Vector3 muzzleRecoilOffset;
        private float muzzleRecoilTimer;

        private Queue<BallView> waitingBalls =
            new Queue<BallView>();

        // 颜色权重缓存，避免每发球都遍历整张球阵
        private readonly Dictionary<int, int> colorCounts =
            new Dictionary<int, int>();

        private readonly List<int> colorKeys =
            new List<int>();

        private readonly Queue<GridPosition> frontierAirQueue =
            new Queue<GridPosition>();

        private readonly HashSet<GridPosition> frontierVisitedAir =
            new HashSet<GridPosition>();

        private readonly HashSet<GridPosition> exposedBallCells =
            new HashSet<GridPosition>();

        private readonly List<GridPosition> neighborBuffer =
            new List<GridPosition>(6);

        private bool colorCacheDirty = true;

        public bool CanShoot =>
            ready &&
            !isAnimatingQueue &&
            remainingShots > 0 &&
            waitingBalls.Count > 0 &&
            !IsBlockedByGridOrFalls();

        private bool IsBlockedByGridOrFalls()
        {
            if (grid != null && grid.IsShifting)
                return true;

            if (!waitGridClearBeforeShoot)
                return false;

            if (grid != null && grid.HasPendingForwardShift)
                return true;

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            return detachManager != null && detachManager.HasActiveFalls;
        }

        /// <summary>是否还有剩余弹药。</summary>
        public bool HasAmmo => remainingShots > 0;

        /// <summary>剩余弹药数量，供 UI 显示。</summary>
        public int RemainingShots => remainingShots;

        /// <summary>本局初始弹药上限。</summary>
        public int InitialShotCount => activeLevelShotCount > 0 ? activeLevelShotCount : initialShotCount;

        /// <summary>
        /// 当前主球（即将发射的那颗）的颜色索引。
        /// 取不到时返回 -1，调用方应自行决定兜底颜色
        /// （注意 -1 同时也是奖励球的 BonusColorIndex，
        ///  但奖励球永远不会进入发射队列，所以这里不会有歧义）。
        /// 供瞄准线按球色染色使用。
        /// </summary>
        public int CurrentBallColorType
        {
            get
            {
                if (waitingBalls.Count == 0)
                    return -1;

                BallView mainBall = waitingBalls.Peek();

                return mainBall != null ? mainBall.ColorType : -1;
            }
        }

        /// <summary>
        /// 按颜色索引取该颜色的代表色。
        /// 优先从球池的 BallColorConfig 里取材质主色，
        /// 这样瞄准线颜色和球体颜色永远一致。
        /// 索引 &lt; 0 时返回 false，由调用方使用兜底色。
        /// </summary>
        public bool TryGetColorOfType(int colorType, out Color color)
        {
            color = Color.white;

            if (colorType < 0 || pool == null)
                return false;

            return pool.TryGetColorOfType(colorType, out color);
        }

        /// <summary>
        /// 是否有一发球正在飞行 / 尚未结算。
        /// 供 GameFlow 判断「弹药耗尽」时避免误判。
        /// </summary>
        public bool IsRoundResolving => !ready || isAnimatingQueue;

        /// <summary>
        /// 当前是否有一发发射球仍在飞行碰撞结算中（不含发射后待机队列切换动画）。
        /// </summary>
        public bool IsProjectileInFlight => !ready && !isAnimatingQueue;

        private void Awake()
        {
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            mainCamera = Camera.main;

            if (muzzle != null)
            {
                muzzleRestLocalPos = muzzle.localPosition;
                hasMuzzleRestPos = true;
            }
        }

        private void Update()
        {
            UpdateActivePropOnMainBall();

            if (!hasMuzzleRestPos || muzzle == null || muzzleRecoilTimer <= 0f)
                return;

            muzzleRecoilTimer -= Time.deltaTime;
            float duration = Mathf.Max(0.01f, launchRecoilDuration);
            float t = 1f - Mathf.Clamp01(muzzleRecoilTimer / duration);

            // 快速后坐后以过冲小弹簧回位
            float spring = 1f - Mathf.Pow(1f - t, 3f);
            muzzle.localPosition = Vector3.LerpUnclamped(
                muzzleRestLocalPos + muzzleRecoilOffset,
                muzzleRestLocalPos,
                spring
            );

            if (muzzleRecoilTimer <= 0f)
                muzzle.localPosition = muzzleRestLocalPos;
        }

        /// <summary>
        /// 激活指定道具并强化当前主发射球。
        /// 若已有其他道具待发，会先退还旧道具再切换，避免误点浪费。
        /// </summary>
        public bool TryActivateProp(PropType propType)
        {
            if (propType == PropType.None || !CanShoot || waitingBalls.Count == 0)
                return false;

            if (activeProp == propType)
                return false;

            BallView mainBall = waitingBalls.Peek();
            if (mainBall == null)
                return false;

            if (propType == PropType.Homing &&
                FindNearestSameColorTarget(mainBall.ColorType, GetLaunchWorldPosition()) == null)
            {
                PropSystem.NotifyMessage(PropType.Homing, "当前球阵没有同色球，追踪球暂不可用");
                return false;
            }

            if (!PropSystem.TryConsume(propType, 1))
                return false;

            // 若切换道具，先退还之前尚未发射的旧道具
            if (activeProp != PropType.None)
            {
                PropSystem.AddCount(activeProp, 1);
            }

            activeProp = propType;
            rainbowCycleTimer = 0f;

            if (activeProp == PropType.Rainbow)
            {
                rainbowOriginalColor = mainBall.ColorType;
                RebuildRainbowCandidates();
                AdvanceRainbowColor(mainBall);
            }
            else
            {
                rainbowOriginalColor = -1;
            }

            // 激活瞬间播放一次能量闪光并立刻开启发射球光环
            Color auraCol = Color.white;
            TryGetColorOfType(mainBall.ColorType, out auraCol);
            BallFlightEffects fx = BallFlightEffects.Get();
            if (fx != null)
            {
                fx.PlayImpact(mainBall.transform.position, Vector2.up, auraCol, BallImpactKind.Land);
                fx.SetLauncherPropAura(activeProp, mainBall.transform.position, GetProjectileCollisionRadius(), auraCol);
            }

            GameAudioManager.PlayPropActivate();
            ActivePropChanged?.Invoke(activeProp);
            return true;
        }

        /// <summary>
        /// 清理待发道具状态；refundIfArmed=true 时退还尚未发射的道具次数。
        /// </summary>
        public void ClearActiveProp(bool refundIfArmed)
        {
            if (activeProp == PropType.None)
                return;

            PropType oldProp = activeProp;
            activeProp = PropType.None;
            rainbowCycleTimer = 0f;

            if (refundIfArmed)
                PropSystem.AddCount(oldProp, 1);

            if (waitingBalls.Count > 0)
            {
                BallView mainBall = waitingBalls.Peek();
                if (mainBall != null)
                {
                    mainBall.transform.localScale = Vector3.one * mainBallScale;
                    if (oldProp == PropType.Rainbow && rainbowOriginalColor >= 0 && pool != null)
                        pool.TryApplyColor(mainBall, rainbowOriginalColor);
                }
            }

            rainbowOriginalColor = -1;
            BallFlightEffects.TryGet()?.ClearLauncherPropAura();
            ActivePropChanged?.Invoke(PropType.None);
        }

        private void UpdateActivePropOnMainBall()
        {
            if (activeProp == PropType.None || !ready || isAnimatingQueue || waitingBalls.Count == 0)
                return;

            BallView mainBall = waitingBalls.Peek();
            if (mainBall == null)
                return;

            // 待发强化球脉动缩放，直观提示当前主球处于道具强化态
            float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 8.5f);
            mainBall.transform.localScale = Vector3.one * (mainBallScale * pulse);

            if (activeProp == PropType.Rainbow)
            {
                rainbowCycleTimer += Time.deltaTime;
                float interval = Mathf.Max(0.15f, rainbowColorCycleInterval);
                if (rainbowCycleTimer >= interval)
                {
                    rainbowCycleTimer -= interval;
                    AdvanceRainbowColor(mainBall);
                }
            }

            // 持续更新主球道具光环的位置与颜色（彩虹球变色时实时同步）
            Color auraCol = Color.white;
            TryGetColorOfType(mainBall.ColorType, out auraCol);
            BallFlightEffects.Get()?.SetLauncherPropAura(
                activeProp,
                mainBall.transform.position,
                GetProjectileCollisionRadius(),
                auraCol);
        }

        private void RebuildRainbowCandidates()
        {
            rainbowCandidateColors.Clear();
            if (grid != null)
            {
                for (int r = 0; r < grid.RowCount; r++)
                {
                    for (int c = 0; c < grid.ColumnCount; c++)
                    {
                        BallView b = grid.GetBall(new GridPosition(r, c));
                        if (b == null || b.ColorType < 0)
                            continue;
                        if (!rainbowCandidateColors.Contains(b.ColorType))
                            rainbowCandidateColors.Add(b.ColorType);
                    }
                }
            }

            if (rainbowCandidateColors.Count < 2)
            {
                rainbowCandidateColors.Clear();
                int count = Mathf.Max(2, totalColors);
                for (int i = 0; i < count; i++)
                    rainbowCandidateColors.Add(i);
            }

            rainbowCandidateColors.Sort();
        }

        private void AdvanceRainbowColor(BallView mainBall)
        {
            if (mainBall == null || pool == null)
                return;

            if (rainbowCandidateColors.Count == 0)
                RebuildRainbowCandidates();

            if (rainbowCandidateColors.Count == 0)
                return;

            int currentColor = mainBall.ColorType;
            int nextIdx = (rainbowCycleIndex + 1) % rainbowCandidateColors.Count;
            if (rainbowCandidateColors[nextIdx] == currentColor && rainbowCandidateColors.Count > 1)
                nextIdx = (nextIdx + 1) % rainbowCandidateColors.Count;

            rainbowCycleIndex = nextIdx;
            pool.TryApplyColor(mainBall, rainbowCandidateColors[rainbowCycleIndex]);
        }

        private BallView FindNearestSameColorTarget(int colorType, Vector3 fromWorld)
        {
            if (grid == null || colorType < 0)
                return null;

            ConnectedRegionFinder finder = new ConnectedRegionFinder(grid);
            BallView bestClusterBall = null;
            float bestClusterDistSq = float.MaxValue;

            BallView bestAnyBall = null;
            float bestAnyDistSq = float.MaxValue;

            for (int r = 0; r < grid.RowCount; r++)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    BallView b = grid.GetBall(new GridPosition(r, c));
                    if (b == null || !b.HasGridPosition || b.IsReleased || b.ColorType != colorType)
                        continue;

                    float distSq = (b.transform.position - fromWorld).sqrMagnitude;
                    if (distSq < bestAnyDistSq)
                    {
                        bestAnyDistSq = distSq;
                        bestAnyBall = b;
                    }

                    // 优先追踪连通数 >= 2 的同色区域，确保发射球命中后必触发消除
                    List<BallView> region = finder.Find(b);
                    if (region != null && region.Count >= 2 && distSq < bestClusterDistSq)
                    {
                        bestClusterDistSq = distSq;
                        bestClusterBall = b;
                    }
                }
            }

            return bestClusterBall != null ? bestClusterBall : bestAnyBall;
        }

        private void Start()
        {
            // 若 LevelManager.Start() 已提前完成初始化，则不再重复生成，避免队列出现多余球
            if (queueInitialized)
                return;

            remainingShots = initialShotCount;

            // 场景中有球阵时直接初始化队列；若等待 LevelManager 加载，则由 LoadLevel 统一触发
            if (grid != null && grid.CountBalls() > 0)
            {
                InitializeQueueForLevel();
            }
        }

        /// <summary>
        /// 关卡加载完成后初始化发射队列，确保在球阵与颜色缓存就绪后只生成一次，并按关卡自动匹配弹药数。
        /// </summary>
        public void InitializeQueueForLevel(int jsonShotCount = 0)
        {
            ClearActiveProp(refundIfArmed: true);
            StopAllCoroutines();
            isAnimatingQueue = false;
            ready = true;
            queueInitialized = true;
            ResetMuzzleRecoil();

            while (waitingBalls.Count > 0)
            {
                BallView oldBall = waitingBalls.Dequeue();
                if (oldBall != null && !oldBall.IsReleased && pool != null)
                    pool.Release(oldBall);
            }

            int activeLevel = LevelManager.GetActiveLevelNumber();
            int assistBonusShots = LevelAssistSystem.GetExtraBonusShots(activeLevel);
            activeAssistColorExponent = LevelAssistSystem.GetDominantColorExponent(activeLevel);

            if (jsonShotCount > 0)
            {
                activeLevelShotCount = jsonShotCount;
            }
            else if (autoMatchLevelShotCount && grid != null)
            {
                // 第 1 关保持温和新手体验；第 2 关起（无连败保护时）整体收紧至卡点挑战节奏，提升道具与复活转化
                float levelMult = autoShotDifficultyMultiplier;
                if (activeLevel == 1)
                    levelMult *= 1.15f;
                else if (assistBonusShots == 0)
                    levelMult *= 0.92f;

                activeLevelShotCount = LevelShotCalculator.EstimateFromGrid(
                    grid,
                    levelMult,
                    minAutoShotCount,
                    extraAutoShotBuffer,
                    out int normalCount,
                    out int clusterCount);

                Debug.Log(
                    $"[BallLauncher] 自动匹配关卡发射球数={activeLevelShotCount}（普通球={normalCount}，同色连通簇={clusterCount}，倍率={levelMult:F2}）");
            }
            else
            {
                activeLevelShotCount = Mathf.Max(1, initialShotCount);
            }

            if (assistBonusShots > 0)
            {
                activeLevelShotCount += assistBonusShots;
                Debug.Log($"[BallLauncher] 触发第{activeLevel}关防流失暗保护：额外 +{assistBonusShots} 发（总弹药={activeLevelShotCount}），优势色权重幂次={activeAssistColorExponent:F2}");
            }

            remainingShots = activeLevelShotCount;
            InvalidateColorCache();

            int initialCount = Mathf.Min(2, Mathf.Max(0, remainingShots));
            for (int i = 0; i < initialCount; i++)
                SpawnBallToQueue();

            UpdateQueueVisuals();
        }

        /// <summary>
        /// 弹药耗尽后通过观看激励广告复活续命：立刻补充指定发数并重新填满待发队列。
        /// </summary>
        public void AddExtraShotsAndResume(int extraShots)
        {
            int add = Mathf.Max(1, extraShots);
            remainingShots += add;
            activeLevelShotCount += add;
            InvalidateColorCache();

            int desiredCount = Mathf.Min(2, remainingShots);
            while (waitingBalls.Count < desiredCount)
                SpawnBallToQueue();

            isAnimatingQueue = false;
            ready = true;
            UpdateQueueVisuals();
            Debug.Log($"[BallLauncher] 复活续命补充 +{add} 发，当前剩余弹药={remainingShots}");
        }

        private void SpawnBallToQueue()
        {
            if (pool == null)
                return;

            int randomColor = PickNextColor();

            BallView newBall = pool.Get(randomColor);

            if (newBall == null)
                return;

            if (newBall.Body != null)
            {
                newBall.Body.isKinematic = true;
                newBall.Body.useGravity = false;
            }

            Collider col = newBall.GetComponent<Collider>();

            if (col != null)
                col.enabled = false;

            newBall.transform.position = muzzle.position;
            newBall.transform.rotation = muzzle.rotation;
            newBall.transform.SetParent(muzzle, true);

            newBall.transform.localScale =
                Vector3.one * backupBallScale;

            waitingBalls.Enqueue(newBall);
        }

        /// <summary>
        /// 选择下一发球的颜色。
        /// 加权模式下按球阵剩余各色球的数量占比抽取：
        /// 场上剩得多的颜色更容易被发到，已清空的颜色不会再出现。
        /// </summary>
        private int PickNextColor()
        {
            if (!useWeightedColor || grid == null)
                return Random.Range(0, Mathf.Max(1, totalColors));

            // 第 2 关起且未处于强力暗保护时，按一定概率从全盘剩余颜色中抽取，增加换球/反弹/道具博弈感
            if (prioritizeExposedFrontColors &&
                lateLevelFullBoardColorChance > 0f &&
                activeAssistColorExponent <= 1.01f &&
                LevelManager.GetActiveLevelNumber() >= 2 &&
                Random.value < lateLevelFullBoardColorChance)
            {
                int fullBoardColor = PickRandomRemainingBoardColor();
                if (fullBoardColor >= 0)
                    return fullBoardColor;
            }

            RefreshColorCache();

            if (colorKeys.Count == 0)
                return Random.Range(0, Mathf.Max(1, totalColors));

            float totalWeight = 0f;

            for (int i = 0; i < colorKeys.Count; i++)
                totalWeight += GetWeight(colorCounts[colorKeys[i]]);

            if (totalWeight <= 0f)
                return colorKeys[Random.Range(0, colorKeys.Count)];

            float roll = Random.value * totalWeight;

            for (int i = 0; i < colorKeys.Count; i++)
            {
                int key = colorKeys[i];

                roll -= GetWeight(colorCounts[key]);

                if (roll < 0f)
                    return key;
            }

            return colorKeys[colorKeys.Count - 1];
        }

        private int PickRandomRemainingBoardColor()
        {
            if (grid == null)
                return -1;

            List<int> boardColors = new List<int>(6);
            for (int r = 0; r < grid.RowCount; r++)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    BallView b = grid.GetBall(new GridPosition(r, c));
                    if (b != null && b.ColorType >= 0 && !boardColors.Contains(b.ColorType))
                        boardColors.Add(b.ColorType);
                }
            }

            return boardColors.Count > 0 ? boardColors[Random.Range(0, boardColors.Count)] : -1;
        }

        /// <summary>
        /// 剩余数量越多权重越高，但保留一个最小值，
        /// 让只剩一两个的稀有颜色也有机会被抽到。
        /// </summary>
        private float GetWeight(int remaining)
        {
            float baseWeight = Mathf.Max(minColorWeight, remaining);
            if (activeAssistColorExponent > 1.01f && baseWeight > 1f)
                return Mathf.Pow(baseWeight, activeAssistColorExponent);

            return baseWeight;
        }

        /// <summary>
        /// 重新统计球阵中可抽颜色剩余数量。
        /// 优先统计从底部空气可达的「外露前排/缝隙球」；若前排全被奖励球挡住，再退回统计全场普通球。
        /// </summary>
        private void RefreshColorCache()
        {
            if (!colorCacheDirty)
                return;

            colorCacheDirty = false;
            colorCounts.Clear();
            colorKeys.Clear();

            if (grid == null)
            {
                // 此时拿不到球阵，保持脏标记，下次再算，
                // 否则会缓存一个空结果导致永远发出默认色。
                colorCacheDirty = true;
                return;
            }

            if (prioritizeExposedFrontColors && grid.RowCount > 0 && grid.ColumnCount > 0)
            {
                CollectExposedFrontColors();
            }

            // 兜底：若前排外露球为空（例如全被奖励球遮挡），回退统计全盘普通球
            if (colorKeys.Count == 0)
            {
                for (int r = 0; r < grid.RowCount; r++)
                {
                    for (int c = 0; c < grid.ColumnCount; c++)
                    {
                        AddColorSample(grid.GetBall(new GridPosition(r, c)));
                    }
                }
            }
        }

        private void CollectExposedFrontColors()
        {
            frontierAirQueue.Clear();
            frontierVisitedAir.Clear();
            exposedBallCells.Clear();

            int bottomAirRow = grid.RowCount;

            for (int c = 0; c < grid.ColumnCount; c++)
            {
                grid.GetNeighbors(new GridPosition(bottomAirRow, c), neighborBuffer);
                ProcessAirNeighbors();
            }

            while (frontierAirQueue.Count > 0)
            {
                GridPosition airCell = frontierAirQueue.Dequeue();
                grid.GetNeighbors(airCell, neighborBuffer);
                ProcessAirNeighbors();
            }

            foreach (GridPosition pos in exposedBallCells)
            {
                AddColorSample(grid.GetBall(pos));
            }
        }

        private void ProcessAirNeighbors()
        {
            for (int i = 0; i < neighborBuffer.Count; i++)
            {
                GridPosition next = neighborBuffer[i];
                if (!grid.IsInside(next))
                    continue;

                if (grid.IsEmpty(next))
                {
                    if (frontierVisitedAir.Add(next))
                        frontierAirQueue.Enqueue(next);
                }
                else
                {
                    exposedBallCells.Add(next);
                }
            }
        }

        private void AddColorSample(BallView ball)
        {
            if (ball == null || ball.ColorType < 0)
                return;

            if (colorCounts.TryGetValue(ball.ColorType, out int count))
            {
                colorCounts[ball.ColorType] = count + 1;
            }
            else
            {
                colorCounts.Add(ball.ColorType, 1);
                colorKeys.Add(ball.ColorType);
            }
        }

        /// <summary>
        /// 标记颜色缓存失效。消除、吸附、重开关卡后都需要调用。
        /// </summary>
        public void InvalidateColorCache()
        {
            colorCacheDirty = true;
        }

        /// <summary>
        /// 更新主球和备选球的静态位置。
        /// 发射期间和动画期间不更新。
        /// </summary>
        public void UpdateQueueVisuals()
        {
            if (!ready || isAnimatingQueue)
                return;

            Queue<BallView> cleanQueue =
                new Queue<BallView>();

            while (waitingBalls.Count > 0)
            {
                BallView ball = waitingBalls.Dequeue();

                if (ball != null)
                    cleanQueue.Enqueue(ball);
            }

            waitingBalls = cleanQueue;

            if (waitingBalls.Count == 0)
                return;

            BallView[] balls = waitingBalls.ToArray();

            if (balls.Length > 0 && balls[0] != null)
            {
                balls[0].transform.position =
                    GetLaunchWorldPosition();

                balls[0].transform.localScale =
                    Vector3.one * mainBallScale;

                balls[0].name = "MainBall";
            }

            if (balls.Length > 1 && balls[1] != null)
            {
                balls[1].transform.position =
                    GetBackupWorldPosition();

                balls[1].transform.localScale =
                    Vector3.one * backupBallScale;

                balls[1].name = "BackupBall";
            }
        }

        /// <summary>
        /// 获取备选球位置。
        /// </summary>
        private Vector3 GetBackupWorldPosition()
        {
            return muzzle.position +
                   muzzle.TransformVector(backupBallOffset);
        }

        /// <summary>
        /// 检查是否点中主球。
        /// </summary>
        public bool IsPointerOnMainBall(Vector2 screenPos)
        {
            if (!ready || isAnimatingQueue || waitingBalls.Count == 0)
                return false;

            BallView mainBall = waitingBalls.Peek();

            if (mainBall == null)
                return false;

            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam == null)
                return false;

            Vector3 screenPt = cam.WorldToScreenPoint(mainBall.transform.position);
            float threshold = GetScaledClickThreshold(150f);

            return Vector2.Distance(screenPos, screenPt) < threshold;
        }

        /// <summary>
        /// 检查是否点中备选球。
        /// </summary>
        public bool IsPointerOnBackupBall(Vector2 screenPos)
        {
            if (!ready || isAnimatingQueue || waitingBalls.Count < 2)
                return false;

            BallView backupBall = null;
            int idx = 0;
            foreach (BallView ball in waitingBalls)
            {
                if (idx == 1)
                {
                    backupBall = ball;
                    break;
                }
                idx++;
            }

            if (backupBall == null)
                return false;

            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            if (cam == null)
                return false;

            Vector3 screenPt = cam.WorldToScreenPoint(backupBall.transform.position);
            float threshold = GetScaledClickThreshold(120f);

            return Vector2.Distance(screenPos, screenPt) < threshold;
        }

        private static float GetScaledClickThreshold(float basePxAt1080p)
        {
            float scale = Screen.height > 0 ? Screen.height / 1080f : 1f;
            return basePxAt1080p * Mathf.Max(0.5f, scale);
        }

        /// <summary>
        /// 手动交换主球和备选球。
        /// </summary>
        public void SwapQueue()
        {
            if (!ready ||
                isAnimatingQueue ||
                waitingBalls.Count < 2)
            {
                return;
            }

            // 交换主/备球前先取消已激活的道具并退还次数、恢复原色与清除光环，避免状态串球
            ClearActiveProp(refundIfArmed: true);

            BallView[] ballsArray = waitingBalls.ToArray();

            BallView mainBall = ballsArray[0];
            BallView backupBall = ballsArray[1];

            waitingBalls.Clear();

            waitingBalls.Enqueue(backupBall);
            waitingBalls.Enqueue(mainBall);

            StartQueueAnimation();
            GameAudioManager.PlaySwap();
            QueueSwapped?.Invoke();
        }

        /// <summary>
        /// 发射主球。
        /// 发射后主球位置保持空白。
        /// </summary>
        public bool TryShoot(int indexToShoot, Vector2 direction)
        {
            if (!CanShoot ||
                direction.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            UpdateQueueVisuals();

            if (indexToShoot < 0 ||
                indexToShoot >= waitingBalls.Count)
            {
                return false;
            }

            BallView[] ballsArray = waitingBalls.ToArray();

            BallView projectile = ballsArray[indexToShoot];

            if (projectile == null)
                return false;

            waitingBalls.Clear();

            for (int i = 0; i < ballsArray.Length; i++)
            {
                if (i != indexToShoot &&
                    ballsArray[i] != null)
                {
                    waitingBalls.Enqueue(ballsArray[i]);
                }
            }

            projectile.transform.SetParent(null);

            projectile.transform.position =
                GetLaunchWorldPosition();

            projectile.transform.localScale =
                Vector3.one * mainBallScale;

            Collider col = projectile.GetComponent<Collider>();

            if (col != null)
                col.enabled = true;

            ProjectileController controller =
                projectile.GetComponent<ProjectileController>();

            if (controller == null)
            {
                controller =
                    projectile.gameObject.AddComponent<ProjectileController>();
            }

            Vector3 launchWorldPos = GetLaunchWorldPosition();
            Vector2 muzzleLocal =
                planeController.WorldToPlane(
                    launchWorldPos
                );

            Vector2 dirNorm = direction.normalized;
            PropType shotProp = activeProp;
            if (activeProp != PropType.None)
            {
                activeProp = PropType.None;
                rainbowOriginalColor = -1;
                BallFlightEffects.TryGet()?.ClearLauncherPropAura();
                ActivePropChanged?.Invoke(PropType.None);
            }

            if (shotProp == PropType.Homing)
            {
                BallView homingTarget = FindNearestSameColorTarget(projectile.ColorType, launchWorldPos);
                if (homingTarget != null)
                {
                    controller.LaunchHoming(
                        this,
                        planeController,
                        muzzleLocal,
                        dirNorm,
                        homingTarget,
                        matchManager,
                        pool,
                        projectileSpeed * Mathf.Max(1f, homingSpeedMultiplier),
                        projectileRadius
                    );
                }
                else
                {
                    PropSystem.RefundOne(PropType.Homing, "当前球阵没有同色球，追踪球已返还");
                    controller.Launch(
                        this,
                        planeController,
                        muzzleLocal,
                        dirNorm,
                        matchManager,
                        pool,
                        projectileSpeed,
                        projectileRadius,
                        ballLayers,
                        minX,
                        maxX,
                        maxWallBounceCount,
                        maxTravelDistance,
                        PropType.None
                    );
                }
            }
            else
            {
                controller.Launch(
                    this,
                    planeController,
                    muzzleLocal,
                    dirNorm,
                    matchManager,
                    pool,
                    projectileSpeed,
                    projectileRadius,
                    ballLayers,
                    minX,
                    maxX,
                    maxWallBounceCount,
                    maxTravelDistance,
                    shotProp
                );
            }

            TriggerLaunchFeedback(projectile, muzzleLocal, dirNorm, launchWorldPos);

            remainingShots--;

            // 锁定队列视觉。
            // 不移动备选球，主球位置保持空白。
            ready = false;
            ShotFired?.Invoke();

            return true;
        }

        private void TriggerLaunchFeedback(
            BallView projectile,
            Vector2 muzzleLocal,
            Vector2 dirNorm,
            Vector3 launchWorldPos)
        {
            Vector3 worldDir = planeController != null
                ? (planeController.PlaneToWorld(muzzleLocal + dirNorm) -
                   planeController.PlaneToWorld(muzzleLocal))
                : Vector3.up;

            if (muzzle != null && hasMuzzleRestPos)
            {
                Vector3 localRecoilDir = muzzle.parent != null
                    ? muzzle.parent.InverseTransformDirection(worldDir)
                    : worldDir;

                if (localRecoilDir.sqrMagnitude > 0.0001f)
                {
                    muzzleRecoilOffset = -localRecoilDir.normalized * launchRecoilDistance;
                    muzzleRecoilTimer = launchRecoilDuration;
                    muzzle.localPosition = muzzleRestLocalPos + muzzleRecoilOffset;
                }
            }

            Color flashColor = Color.white;
            if (projectile != null)
                TryGetColorOfType(projectile.ColorType, out flashColor);

            BallFlightEffects.Get().PlayMuzzleFlash(
                launchWorldPos,
                new Vector2(worldDir.x, worldDir.y),
                flashColor,
                GetProjectileCollisionRadius()
            );

            BallImpactFeedback.Get().PlayLaunchFeedback();
            GameAudioManager.PlayShoot();
        }

        private void ResetMuzzleRecoil()
        {
            muzzleRecoilTimer = 0f;
            if (muzzle != null && hasMuzzleRestPos)
                muzzle.localPosition = muzzleRestLocalPos;
        }

        /// <summary>
        /// 发射球完成碰撞处理后调用。
        /// </summary>
        public void OnRoundResolved()
        {
            if (isAnimatingQueue)
                return;

            ready = false;

            // 仅补充剩余弹药所需的队列数量，避免最后一发或无弹药时多生成废球
            // 已生成的待发射球颜色保持不变，不在回合结算时中途改色
            int desiredCount = Mathf.Min(2, Mathf.Max(0, remainingShots));

            while (waitingBalls.Count < desiredCount)
            {
                SpawnBallToQueue();
            }

            if (waitingBalls.Count == 0)
            {
                ready = true;
                if (grid != null)
                    grid.TryFlushPendingForwardShift();
                return;
            }

            StartQueueAnimation();
            if (grid != null)
                grid.TryFlushPendingForwardShift();
        }

        /// <summary>
        /// 发射球未命中时调用。
        /// </summary>
        public void OnProjectileMiss()
        {
            OnRoundResolved();
        }

        /// <summary>
        /// 开始队列切换动画。
        /// </summary>
        private void StartQueueAnimation()
        {
            if (isAnimatingQueue)
                return;

            StartCoroutine(AnimateQueueTransition());
        }

        /// <summary>
        /// 两个球沿圆弧轨迹交换位置。
        /// 同时完成缩放动画。
        /// </summary>
        private IEnumerator AnimateQueueTransition()
        {
            BallView[] balls = waitingBalls.ToArray();

            if (balls.Length == 0)
            {
                ready = true;
                yield break;
            }

            isAnimatingQueue = true;
            ready = false;

            BallView mainBall =
                balls.Length > 0 ? balls[0] : null;

            BallView backupBall =
                balls.Length > 1 ? balls[1] : null;

            Vector3 mainStartPosition =
                mainBall != null
                    ? mainBall.transform.position
                    : Vector3.zero;

            Vector3 backupStartPosition =
                backupBall != null
                    ? backupBall.transform.position
                    : Vector3.zero;

            Vector3 mainStartScale =
                mainBall != null
                    ? mainBall.transform.localScale
                    : Vector3.zero;

            Vector3 backupStartScale =
                backupBall != null
                    ? backupBall.transform.localScale
                    : Vector3.zero;

            Vector3 mainTargetPosition =
                GetLaunchWorldPosition();

            Vector3 backupTargetPosition =
                GetBackupWorldPosition();

            Vector3 mainTargetScale =
                Vector3.one * mainBallScale;

            Vector3 backupTargetScale =
                Vector3.one * backupBallScale;

            if (mainBall != null)
                mainBall.name = "MainBall";

            if (backupBall != null)
                backupBall.name = "BackupBall";

            float timer = 0f;

            float duration =
                Mathf.Max(0.01f, queueAnimationDuration);

            float distance = Vector3.Distance(
                mainStartPosition,
                mainTargetPosition
            );

            float arcHeight =
                distance * queueArcHeightMultiplier;

            Vector3 arcDirection =
                queueArcDirection.sqrMagnitude > 0.001f
                    ? queueArcDirection.normalized
                    : Vector3.up;

            while (timer < duration)
            {
                timer += Time.deltaTime;

                float t = Mathf.Clamp01(timer / duration);

                float smoothT =
                    Mathf.SmoothStep(0f, 1f, t);

                if (mainBall != null)
                {
                    mainBall.transform.position =
                        GetArcPosition(
                            mainStartPosition,
                            mainTargetPosition,
                            smoothT,
                            arcHeight,
                            arcDirection
                        );

                    mainBall.transform.localScale =
                        Vector3.Lerp(
                            mainStartScale,
                            mainTargetScale,
                            smoothT
                        );
                }

                if (backupBall != null)
                {
                    backupBall.transform.position =
                        GetArcPosition(
                            backupStartPosition,
                            backupTargetPosition,
                            smoothT,
                            arcHeight,
                            arcDirection
                        );

                    backupBall.transform.localScale =
                        Vector3.Lerp(
                            backupStartScale,
                            backupTargetScale,
                            smoothT
                        );
                }

                yield return null;
            }

            if (mainBall != null)
            {
                mainBall.transform.position =
                    mainTargetPosition;

                mainBall.transform.localScale =
                    mainTargetScale;
            }

            if (backupBall != null)
            {
                backupBall.transform.position =
                    backupTargetPosition;

                backupBall.transform.localScale =
                    backupTargetScale;
            }

            isAnimatingQueue = false;
            ready = true;
        }

        /// <summary>
        /// 根据起点、终点和圆弧高度计算运动位置。
        /// </summary>
        private Vector3 GetArcPosition(
            Vector3 start,
            Vector3 end,
            float t,
            float height,
            Vector3 arcDirection)
        {
            Vector3 position = Vector3.Lerp(start, end, t);

            float arc =
                Mathf.Sin(t * Mathf.PI) * height;

            position += arcDirection * arc;

            return position;
        }

        /// <summary>
        /// 主球中心、瞄准线起点、实际发射起点统一使用这个位置。
        /// </summary>
        public Vector3 GetLaunchWorldPosition()
        {
            Vector3 basePos = muzzle.position;

            if (hasMuzzleRestPos && muzzle.parent != null)
                basePos = muzzle.parent.TransformPoint(muzzleRestLocalPos);
            else if (hasMuzzleRestPos)
                basePos = muzzleRestLocalPos;

            return basePos + muzzle.up * launchHeightOffset;
        }

        /// <summary>
        /// 预测器和实际发射使用相同的碰撞半径。
        /// </summary>
        public float GetProjectileCollisionRadius()
        {
            return projectileRadius * mainBallScale;
        }

        /// <summary>
        /// 重开关卡时重置发射器。
        /// </summary>
        public void ResetForRestart()
        {
            ClearActiveProp(refundIfArmed: true);
            // 停止队列动画
            StopAllCoroutines();

            isAnimatingQueue = false;
            ready = true;

            // 回收等待发射的球
            while (waitingBalls.Count > 0)
            {
                BallView ball = waitingBalls.Dequeue();

                if (ball != null &&
                    !ball.IsReleased &&
                    pool != null)
                {
                    pool.Release(ball);
                }
            }

            // 仅清理当前真正处于飞行中的发射球，避免误回收已吸附进网格的球
            ProjectileController[] projectiles =
                FindObjectsOfType<ProjectileController>();

            foreach (ProjectileController projectile in projectiles)
            {
                if (projectile == null || !projectile.enabled)
                    continue;

                BallView ball = projectile.GetComponent<BallView>();

                projectile.StopProjectile();

                if (ball != null &&
                    !ball.IsReleased &&
                    pool != null)
                {
                    pool.Release(ball);
                }
            }

            BallFlightEffects.TryGet()?.ClearAll();
            BallImpactFeedback.TryGet()?.ClearAll();
            ResetMuzzleRecoil();

            // 恢复初始发射次数与初始化标记
            remainingShots = InitialShotCount;
            queueInitialized = false;

            // 重开后球色分布已变化，强制重算权重
            InvalidateColorCache();

            Debug.Log("[BallLauncher] 发射器重置完成");
        }
    }
}
