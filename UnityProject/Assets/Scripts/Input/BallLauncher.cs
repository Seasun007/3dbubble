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
        [SerializeField, Min(0f)] private float launchRecoilDistance = 0.28f;
        [SerializeField, Min(0.01f)] private float launchRecoilDuration = 0.18f;

        [Header("Safety Sync")]
        [Tooltip("掉落球尚未离开球阵区域或球阵正在前移对齐时，暂缓发射下一球，避免球阵移动与掉落/发射冲突")]
        [SerializeField] private bool waitGridClearBeforeShoot = true;

        [Tooltip("掉落球离开球阵最底排多少个球径后，即可提前发射下一颗")]
        [SerializeField, Min(0f)] private float fallClearanceDiameters = 2.0f;

        [Tooltip("单批掉落球最多阻塞发射多久（秒），超时自动放行防止卡顿")]
        [SerializeField, Min(0.1f)] private float maxFallBlockSeconds = 0.6f;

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
        private Vector3 muzzleRestLocalScale;
        private bool hasMuzzleRestScale;
        private Vector3 muzzleRecoilOffset;
        private float muzzleRecoilTimer;

        private Queue<BallView> waitingBalls =
            new Queue<BallView>();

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
            // 情况二：正在前移、待前移，或最前排已空，立刻锁死发射，杜绝抢发
            if (grid != null && grid.ShouldBlockNewShotForShift)
                return true;

            if (!waitGridClearBeforeShoot)
                return false;

            // 情况一：普通消除，掉落球离开球阵安全距离即可发射
            return BallFallController.HasFallerNearGrid(
                grid,
                GetProjectileCollisionRadius(),
                fallClearanceDiameters,
                maxFallBlockSeconds
            );
        }

        public bool HasAmmo => remainingShots > 0;
        public int RemainingShots => remainingShots;
        public int InitialShotCount => activeLevelShotCount > 0 ? activeLevelShotCount : initialShotCount;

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

        public bool TryGetColorOfType(int colorType, out Color color)
        {
            color = Color.white;

            if (colorType < 0 || pool == null)
                return false;

            return pool.TryGetColorOfType(colorType, out color);
        }

        public bool IsRoundResolving => !ready || isAnimatingQueue;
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
                muzzleRestLocalScale = muzzle.localScale;
                hasMuzzleRestScale = true;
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

            // 快速后坐后带轻微过冲回弹（比纯三次方缓动更有弹性）
            float spring = 1f - Mathf.Exp(-7.5f * t) * Mathf.Cos(t * Mathf.PI * 1.6f);
            muzzle.localPosition = Vector3.LerpUnclamped(
                muzzleRestLocalPos + muzzleRecoilOffset,
                muzzleRestLocalPos,
                spring
            );

            if (hasMuzzleRestScale)
            {
                // 出膛瞬间炮口轻微压扁变宽，随后弹回原状
                float squash = Mathf.Exp(-9f * t) * Mathf.Cos(t * Mathf.PI * 1.4f);
                muzzle.localScale = Vector3.Scale(
                    muzzleRestLocalScale,
                    new Vector3(1f + 0.14f * squash, 1f - 0.16f * squash, 1f + 0.08f * squash)
                );
            }

            if (muzzleRecoilTimer <= 0f)
            {
                muzzle.localPosition = muzzleRestLocalPos;
                if (hasMuzzleRestScale)
                    muzzle.localScale = muzzleRestLocalScale;
            }
        }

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
            if (queueInitialized)
                return;

            remainingShots = initialShotCount;

            if (grid != null && grid.CountBalls() > 0)
            {
                InitializeQueueForLevel();
            }
        }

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
            newBall.transform.localScale = Vector3.one * backupBallScale;

            waitingBalls.Enqueue(newBall);
        }

        private int PickNextColor()
        {
            if (!useWeightedColor || grid == null)
                return Random.Range(0, Mathf.Max(1, totalColors));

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

        private float GetWeight(int remaining)
        {
            float baseWeight = Mathf.Max(minColorWeight, remaining);
            if (activeAssistColorExponent > 1.01f && baseWeight > 1f)
                return Mathf.Pow(baseWeight, activeAssistColorExponent);

            return baseWeight;
        }

        private void RefreshColorCache()
        {
            if (!colorCacheDirty)
                return;

            colorCacheDirty = false;
            colorCounts.Clear();
            colorKeys.Clear();

            if (grid == null)
            {
                colorCacheDirty = true;
                return;
            }

            if (prioritizeExposedFrontColors && grid.RowCount > 0 && grid.ColumnCount > 0)
            {
                CollectExposedFrontColors();
            }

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

        public void InvalidateColorCache()
        {
            colorCacheDirty = true;
        }

        public void UpdateQueueVisuals()
        {
            if (!ready || isAnimatingQueue)
                return;

            Queue<BallView> cleanQueue = new Queue<BallView>();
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
                balls[0].transform.position = GetLaunchWorldPosition();
                balls[0].transform.localScale = Vector3.one * mainBallScale;
                balls[0].name = "MainBall";
            }

            if (balls.Length > 1 && balls[1] != null)
            {
                balls[1].transform.position = GetBackupWorldPosition();
                balls[1].transform.localScale = Vector3.one * backupBallScale;
                balls[1].name = "BackupBall";
            }
        }

        private Vector3 GetBackupWorldPosition()
        {
            return muzzle.position + muzzle.TransformVector(backupBallOffset);
        }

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

        public void SwapQueue()
        {
            if (!ready || isAnimatingQueue || waitingBalls.Count < 2)
                return;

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

        public bool TryShoot(int indexToShoot, Vector2 direction)
        {
            if (!CanShoot || direction.sqrMagnitude < 0.0001f)
                return false;

            UpdateQueueVisuals();

            if (indexToShoot < 0 || indexToShoot >= waitingBalls.Count)
                return false;

            BallView[] ballsArray = waitingBalls.ToArray();
            BallView projectile = ballsArray[indexToShoot];

            if (projectile == null)
                return false;

            waitingBalls.Clear();
            for (int i = 0; i < ballsArray.Length; i++)
            {
                if (i != indexToShoot && ballsArray[i] != null)
                    waitingBalls.Enqueue(ballsArray[i]);
            }

            projectile.transform.SetParent(null);
            projectile.transform.position = GetLaunchWorldPosition();
            projectile.transform.localScale = Vector3.one * mainBallScale;

            Collider col = projectile.GetComponent<Collider>();
            if (col != null)
                col.enabled = true;

            ProjectileController controller = projectile.GetComponent<ProjectileController>();
            if (controller == null)
                controller = projectile.gameObject.AddComponent<ProjectileController>();

            Vector3 launchWorldPos = GetLaunchWorldPosition();
            Vector2 muzzleLocal = planeController.WorldToPlane(launchWorldPos);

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

            BallImpactFeedback.Get().PlayLaunchFeedback(worldDir);
            GameAudioManager.PlayShoot();
        }

        private void ResetMuzzleRecoil()
        {
            muzzleRecoilTimer = 0f;
            if (muzzle != null && hasMuzzleRestPos)
                muzzle.localPosition = muzzleRestLocalPos;
            if (muzzle != null && hasMuzzleRestScale)
                muzzle.localScale = muzzleRestLocalScale;
        }

        public void OnRoundResolved()
        {
            if (isAnimatingQueue)
                return;

            ready = false;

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

        public void OnProjectileMiss()
        {
            OnRoundResolved();
        }

        private void StartQueueAnimation()
        {
            if (isAnimatingQueue)
                return;

            StartCoroutine(AnimateQueueTransition());
        }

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

            BallView mainBall = balls.Length > 0 ? balls[0] : null;
            BallView backupBall = balls.Length > 1 ? balls[1] : null;

            Vector3 mainStartPosition = mainBall != null ? mainBall.transform.position : Vector3.zero;
            Vector3 backupStartPosition = backupBall != null ? backupBall.transform.position : Vector3.zero;
            Vector3 mainStartScale = mainBall != null ? mainBall.transform.localScale : Vector3.zero;
            Vector3 backupStartScale = backupBall != null ? backupBall.transform.localScale : Vector3.zero;

            Vector3 mainTargetPosition = GetLaunchWorldPosition();
            Vector3 backupTargetPosition = GetBackupWorldPosition();
            Vector3 mainTargetScale = Vector3.one * mainBallScale;
            Vector3 backupTargetScale = Vector3.one * backupBallScale;

            if (mainBall != null)
                mainBall.name = "MainBall";

            if (backupBall != null)
                backupBall.name = "BackupBall";

            float timer = 0f;
            float duration = Mathf.Max(0.01f, queueAnimationDuration);
            float distance = Vector3.Distance(mainStartPosition, mainTargetPosition);
            float arcHeight = distance * queueArcHeightMultiplier;
            Vector3 arcDirection = queueArcDirection.sqrMagnitude > 0.001f
                ? queueArcDirection.normalized
                : Vector3.up;

            while (timer < duration)
            {
                timer += Time.deltaTime;
                float t = Mathf.Clamp01(timer / duration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);

                if (mainBall != null)
                {
                    mainBall.transform.position = GetArcPosition(mainStartPosition, mainTargetPosition, smoothT, arcHeight, arcDirection);
                    mainBall.transform.localScale = Vector3.Lerp(mainStartScale, mainTargetScale, smoothT);
                }

                if (backupBall != null)
                {
                    backupBall.transform.position = GetArcPosition(backupStartPosition, backupTargetPosition, smoothT, arcHeight, arcDirection);
                    backupBall.transform.localScale = Vector3.Lerp(backupStartScale, backupTargetScale, smoothT);
                }

                yield return null;
            }

            if (mainBall != null)
            {
                mainBall.transform.position = mainTargetPosition;
                mainBall.transform.localScale = mainTargetScale;
            }

            if (backupBall != null)
            {
                backupBall.transform.position = backupTargetPosition;
                backupBall.transform.localScale = backupTargetScale;
            }

            isAnimatingQueue = false;
            ready = true;
        }

        private Vector3 GetArcPosition(
            Vector3 start,
            Vector3 end,
            float t,
            float height,
            Vector3 arcDirection)
        {
            Vector3 position = Vector3.Lerp(start, end, t);
            float arc = Mathf.Sin(t * Mathf.PI) * height;
            position += arcDirection * arc;
            return position;
        }

        public Vector3 GetLaunchWorldPosition()
        {
            Vector3 basePos = muzzle.position;

            if (hasMuzzleRestPos && muzzle.parent != null)
                basePos = muzzle.parent.TransformPoint(muzzleRestLocalPos);
            else if (hasMuzzleRestPos)
                basePos = muzzleRestLocalPos;

            return basePos + muzzle.up * launchHeightOffset;
        }

        public float GetProjectileCollisionRadius()
        {
            return projectileRadius * mainBallScale;
        }

        public void ResetForRestart()
        {
            ClearActiveProp(refundIfArmed: true);
            StopAllCoroutines();

            isAnimatingQueue = false;
            ready = true;

            while (waitingBalls.Count > 0)
            {
                BallView ball = waitingBalls.Dequeue();
                if (ball != null && !ball.IsReleased && pool != null)
                    pool.Release(ball);
            }

            ProjectileController[] projectiles = FindObjectsOfType<ProjectileController>();
            foreach (ProjectileController projectile in projectiles)
            {
                if (projectile == null || !projectile.enabled)
                    continue;

                BallView ball = projectile.GetComponent<BallView>();
                projectile.StopProjectile();

                if (ball != null && !ball.IsReleased && pool != null)
                    pool.Release(ball);
            }

            BallFlightEffects.TryGet()?.ClearAll();
            BallImpactFeedback.TryGet()?.ClearAll();
            ResetMuzzleRecoil();

            remainingShots = InitialShotCount;
            queueInitialized = false;
            InvalidateColorCache();

            Debug.Log("[BallLauncher] 发射器重置完成");
        }
    }
}