using System;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class LevelManager : MonoBehaviour
    {
        public const string SavedLevelPrefsKey = "HexBubble_CurrentLevel";

        public static LevelManager Instance { get; private set; }

        /// <summary>关卡切换或加载完成时触发，参数为当前关数（从 1 开始）。</summary>
        public static event Action<int> LevelChanged;

        [Header("JSON 文件 (在 Resources/Levels 下)")]
        public string jsonFileName = "Level_01";

        [Header("多关卡递进与进度")]
        [Tooltip("关卡文件名前缀，如 Level_ 对应 Level_01、Level_02、Level_03...")]
        [SerializeField] private string levelFilePrefix = "Level_";

        [Tooltip("没有存档时的起始关数")]
        [SerializeField, Min(1)] private int startLevelNumber = 1;

        [Tooltip("是否自动保存并读取当前关数进度")]
        [SerializeField] private bool saveProgress = true;

        [Tooltip("当 Resources/Levels 下找不到对应 Level_XX.json 时，按关数自动生成不重复的成簇关卡，支持一直往后打")]
        [SerializeField] private bool autoGenerateWhenFileMissing = true;

        [Header("缺省自动生成关卡参数（仅在无对应 JSON 时使用）")]
        [SerializeField, Min(8)] private int fallbackWidth = 20;
        [SerializeField, Min(10)] private int fallbackBaseHeight = 34;
        [SerializeField, Min(0)] private int fallbackHeightStepPerLevel = 3;
        [SerializeField, Min(12)] private int fallbackMaxHeight = 56;
        [SerializeField, Range(3, 6)] private int fallbackMinColors = 4;
        [SerializeField, Range(3, 6)] private int fallbackMaxColors = 6;

        [Header("核心组件")]
        [SerializeField] private BallGrid grid;
        [SerializeField] private HexGridLayout layout;
        [SerializeField] private BallPool pool;
        [SerializeField] private BallLauncher launcher;
        [SerializeField] private BallDetachManager detachManager;

        [Tooltip("可选：接入后重开关卡会重置胜负状态与计分")]
        [SerializeField] private BubbleGameFlow gameFlow;

        [Tooltip("可选：接入后在球阵末尾追加金色奖励行")]
        [SerializeField] private BonusBallManager bonusManager;

        [Header("球阵生成尺寸")]
        [SerializeField, Min(0.01f)]
        private float ballScale = 1f;

        [SerializeField, Min(1f)]
        private float spacingMultiplier = 1.01f;

        [Tooltip("场景前排对齐基准行数（与原 53 行关卡前排位置保持一致；行数少于该值时自动前移对齐到同一前排射击线）")]
        [SerializeField, Min(1)]
        private int referenceFrontRowCount = 53;

        private Vector3 cachedBaseLocalOrigin;
        private bool hasCachedBaseLocalOrigin;

        /// <summary>当前关数（从 1 开始，一直递增）。</summary>
        public int CurrentLevelNumber { get; private set; } = 1;

        /// <summary>当前关卡展示标题（如“第1关”）。</summary>
        public string CurrentLevelDisplayText => FormatLevelTitle(CurrentLevelNumber);

        public static string FormatLevelTitle(int levelNumber)
        {
            return $"第{Mathf.Max(1, levelNumber)}关";
        }

        /// <summary>
        /// 供 UI 在任意时机查询当前关数（即使 LevelManager 尚未 Start 也能读到已存进度）。
        /// </summary>
        public static int GetActiveLevelNumber()
        {
            if (Instance != null && Instance.CurrentLevelNumber > 0)
                return Instance.CurrentLevelNumber;

            LevelManager found = FindObjectOfType<LevelManager>();
            if (found != null && found.CurrentLevelNumber > 0)
                return found.CurrentLevelNumber;

            return Mathf.Max(1, PlayerPrefs.GetInt(SavedLevelPrefsKey, 1));
        }

        private void Awake()
        {
            Instance = this;

            int initialLevel = Mathf.Max(1, startLevelNumber);
            if (saveProgress)
                initialLevel = Mathf.Max(1, PlayerPrefs.GetInt(SavedLevelPrefsKey, initialLevel));

            CurrentLevelNumber = initialLevel;
            jsonFileName = BuildLevelFileName(CurrentLevelNumber);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            LoadLevelByNumber(CurrentLevelNumber, resetSceneState: false, persistProgress: false);
        }

        public string BuildLevelFileName(int levelNumber)
        {
            return $"{levelFilePrefix}{Mathf.Max(1, levelNumber):D2}";
        }

        /// <summary>
        /// 按指定文件名加载关卡（兼容旧调用）。
        /// </summary>
        public void LoadLevel(string levelName)
        {
            if (TryParseLevelNumber(levelName, out int parsed))
                CurrentLevelNumber = parsed;

            jsonFileName = levelName;
            TextAsset jsonAsset = Resources.Load<TextAsset>("Levels/" + levelName);
            if (jsonAsset == null)
            {
                Debug.LogError($"找不到 JSON: Levels/{levelName}");
                return;
            }

            LevelJsonData data = JsonUtility.FromJson<LevelJsonData>(jsonAsset.text);
            if (data == null)
                return;

            BuildLevelFromData(data, levelName);
            LevelChanged?.Invoke(CurrentLevelNumber);
        }

        /// <summary>
        /// 加载第 N 关（N >= 1，可以一直往后递增）：
        /// 1. 优先读取 Resources/Levels/Level_XX.json（或 Level_X.json）；
        /// 2. 若暂未配置该关 JSON，默认自动按关数种子生成成簇新关卡（也可在 Inspector 关闭改走循环兜底）。
        /// </summary>
        public void LoadLevelByNumber(int levelNumber, bool resetSceneState = true, bool persistProgress = true)
        {
            int targetLevel = Mathf.Max(1, levelNumber);
            CurrentLevelNumber = targetLevel;
            jsonFileName = BuildLevelFileName(targetLevel);

            if (saveProgress && persistProgress)
            {
                PlayerPrefs.SetInt(SavedLevelPrefsKey, CurrentLevelNumber);
                PlayerPrefs.Save();
            }

            if (resetSceneState)
                ResetRuntimeObjectsForLevelSwitch();

            LevelJsonData data = ResolveLevelData(targetLevel, out string resolvedLabel);
            if (data == null)
            {
                Debug.LogError($"[LevelManager] 无法加载第 {targetLevel} 关数据！");
                return;
            }

            BuildLevelFromData(data, resolvedLabel);
            LevelChanged?.Invoke(CurrentLevelNumber);
        }

        /// <summary>
        /// 通关后加载下一关（第 1 关 -> 第 2 关 -> 第 3 关 ... 持续递进）。
        /// </summary>
        public void LoadNextLevel()
        {
            Debug.Log($"[LevelManager] 通关进入下一关：{CurrentLevelNumber} -> {CurrentLevelNumber + 1}");
            LoadLevelByNumber(CurrentLevelNumber + 1, resetSceneState: true, persistProgress: true);
        }

        /// <summary>
        /// 重新开始当前关卡，不重新加载场景。
        /// </summary>
        public void RestartLevel()
        {
            Debug.Log($"[LevelManager] 开始重新开始第 {CurrentLevelNumber} 关");
            LoadLevelByNumber(CurrentLevelNumber, resetSceneState: true, persistProgress: false);
            Debug.Log($"[LevelManager] 第 {CurrentLevelNumber} 关重新开始完成");
        }

        /// <summary>
        /// 主菜单点击“开始游戏”时调用：若当前关卡已刚初始化且尚未动过，则直接开打避免二次销毁重建；
        /// 若上一局已消耗弹药/消过球/已结算，则干净重开当前关卡。
        /// </summary>
        public void EnsureCurrentLevelReadyForPlay()
        {
            if (grid == null) grid = FindObjectOfType<BallGrid>();
            if (gameFlow == null) gameFlow = FindObjectOfType<BubbleGameFlow>();
            if (launcher == null) launcher = FindObjectOfType<BallLauncher>();
            if (detachManager == null) detachManager = FindObjectOfType<BallDetachManager>();

            bool isPristine =
                grid != null &&
                grid.NormalBallCount > 0 &&
                gameFlow != null &&
                gameFlow.State == BubbleGameState.Playing &&
                gameFlow.ClearedCount == 0 &&
                launcher != null &&
                !launcher.IsRoundResolving &&
                launcher.RemainingShots == launcher.InitialShotCount &&
                (detachManager == null || !detachManager.HasActiveFalls);

            if (isPristine)
            {
                LevelChanged?.Invoke(CurrentLevelNumber);
                return;
            }

            RestartLevel();
        }

        /// <summary>
        /// 重置本地关卡进度回第 1 关（调试或新档使用）。
        /// </summary>
        [ContextMenu("重置进度到第1关")]
        public void ResetProgressToFirstLevel()
        {
            CurrentLevelNumber = 1;
            jsonFileName = BuildLevelFileName(1);
            if (saveProgress)
            {
                PlayerPrefs.SetInt(SavedLevelPrefsKey, 1);
                PlayerPrefs.Save();
            }
            LevelChanged?.Invoke(CurrentLevelNumber);
        }

        private void ResetRuntimeObjectsForLevelSwitch()
        {
            // 1. 清理正在掉落的球和等待操作
            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();
            if (detachManager != null)
                detachManager.ResetForRestart();

            // 2. 重置胜负状态与奖励球演出
            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();
            if (gameFlow != null)
                gameFlow.ResetForRestart();

            // 3. 重置发射器
            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();
            if (launcher != null)
                launcher.ResetForRestart();

            // 4. 清理旧球阵
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();
            if (pool == null)
                pool = FindObjectOfType<BallPool>();
            if (grid != null)
                grid.ClearBalls(pool);
        }

        private void BuildLevelFromData(LevelJsonData data, string levelLabel)
        {
            Debug.Log($"[LevelManager] LoadLevel 开始 level={levelLabel} (第{CurrentLevelNumber}关) 帧={Time.frameCount}");

            if (grid == null) grid = FindObjectOfType<BallGrid>();
            if (layout == null) layout = FindObjectOfType<HexGridLayout>();
            if (pool == null) pool = FindObjectOfType<BallPool>();
            if (launcher == null) launcher = FindObjectOfType<BallLauncher>();

            if (grid == null || layout == null || pool == null || launcher == null)
            {
                Debug.LogError(
                    "[LevelManager] 缺少必要引用：需要 BallGrid / HexGridLayout / BallPool / BallLauncher",
                    this);
                return;
            }

            grid.InitializeDimensions(data.height, data.width);

            float spacing = ballScale * spacingMultiplier;
            layout.SetSpacing(spacing);

            // 首次记录场景初始 LocalOrigin，确保不同行数关卡切换时前排射击线零漂移
            if (!hasCachedBaseLocalOrigin)
            {
                cachedBaseLocalOrigin = layout.LocalOrigin;
                hasCachedBaseLocalOrigin = true;
            }

            // 无论短关卡还是长关卡，均统一将最前排对齐到基准前排射击线（正值下移、负值上移），确保所有关卡前排高度完全一致
            int alignForwardRows = referenceFrontRowCount - data.height;
            Vector3 alignedOrigin = cachedBaseLocalOrigin;
            if (alignForwardRows != 0)
                alignedOrigin.y -= alignForwardRows * layout.VerticalSpacing;

            layout.SetLocalOrigin(alignedOrigin);
            grid.SyncTargetOriginToLayout();

            for (int r = 0; r < data.height; r++)
            {
                for (int c = 0; c < data.width; c++)
                {
                    int colorIndex = data.GetCell(c, r);
                    if (colorIndex < 0)
                        continue;

                    bool isStone = data.IsCellStone(c, r);
                    BallView ball = pool.Get(isStone ? BallView.StoneColorIndex : colorIndex);
                    if (ball == null)
                    {
                        Debug.LogWarning(
                            $"[LevelManager] 颜色 {colorIndex} 没有可用球，检查 BallColorConfig 是否配齐。");
                        continue;
                    }

                    ball.transform.localScale = Vector3.one * ballScale;
                    if (!isStone)
                        ball.SetLocked(data.IsCellLocked(c, r));
                    grid.TryPlaceBall(ball, new GridPosition(r, c));
                }
            }

            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            if (bonusManager != null)
                bonusManager.AppendBonusRows(ballScale);

            launcher.InvalidateColorCache();
            launcher.InitializeQueueForLevel(data.shotCount);

            Debug.Log($"[LevelManager] LoadLevel 完成 level={levelLabel} (第{CurrentLevelNumber}关) 球数={grid.CountBalls()}");
        }

        private LevelJsonData ResolveLevelData(int levelNumber, out string resolvedLabel)
        {
            // 1. 优先尝试补零格式 Level_01 / Level_02 ...
            string paddedName = BuildLevelFileName(levelNumber);
            TextAsset asset = Resources.Load<TextAsset>("Levels/" + paddedName);
            if (asset != null)
            {
                resolvedLabel = paddedName;
                return JsonUtility.FromJson<LevelJsonData>(asset.text);
            }

            // 2. 兼容不补零格式 Level_1 / Level_2 ...
            string rawName = $"{levelFilePrefix}{levelNumber}";
            if (rawName != paddedName)
            {
                asset = Resources.Load<TextAsset>("Levels/" + rawName);
                if (asset != null)
                {
                    resolvedLabel = rawName;
                    return JsonUtility.FromJson<LevelJsonData>(asset.text);
                }
            }

            // 3. 若该关 JSON 尚未手动制作，默认按关数确定性生成成簇新关卡（可无限往后推关）
            if (autoGenerateWhenFileMissing)
            {
                resolvedLabel = $"{paddedName}(AutoGenerated)";
                return GenerateProceduralLevel(levelNumber);
            }

            // 4. 关闭自动生成时，在已有 Level_XX JSON 中循环兜底
            string fallbackName = BuildLevelFileName(1);
            asset = Resources.Load<TextAsset>("Levels/" + fallbackName);
            if (asset != null)
            {
                resolvedLabel = $"{fallbackName}(LoopFallback)";
                return JsonUtility.FromJson<LevelJsonData>(asset.text);
            }

            resolvedLabel = paddedName;
            return null;
        }

        private LevelJsonData GenerateProceduralLevel(int levelNumber)
        {
            int width = Mathf.Max(8, fallbackWidth);
            int height = Mathf.Clamp(
                fallbackBaseHeight + (levelNumber - 1) * fallbackHeightStepPerLevel,
                12,
                Mathf.Max(12, fallbackMaxHeight));

            int minColors = Mathf.Clamp(fallbackMinColors, 2, 6);
            int maxColors = Mathf.Clamp(fallbackMaxColors, minColors, 6);
            int colorCount = Mathf.Clamp(minColors + (levelNumber - 1) / 2, minColors, maxColors);

            System.Random rng = new System.Random(levelNumber * 7919 + 104729);
            int[,] cells = new int[height, width];
            for (int r = 0; r < height; r++)
                for (int c = 0; c < width; c++)
                    cells[r, c] = -1;

            // 先生成成片对称或随机轮廓，再用六边形区域生长填充成簇同色块，避免满屏孤立异色球
            int patternType = (levelNumber - 1) % 3;
            List<GridPosition> occupied = new List<GridPosition>(width * height);
            for (int r = 0; r < height; r++)
            {
                for (int c = 0; c < width; c++)
                {
                    bool keep = true;
                    if (patternType == 1 && r > height - 10)
                    {
                        float centerDist = Mathf.Abs(c - (width - 1) * 0.5f);
                        keep = centerDist <= (height - r) * 1.15f + 1.5f;
                    }
                    else if (patternType == 2 && r > 4 && r < height - 4)
                    {
                        bool midGap = Mathf.Abs(c - (width - 1) * 0.5f) < 1.6f && ((r / 5) % 2 == 1);
                        keep = !midGap;
                    }

                    if (keep)
                        occupied.Add(new GridPosition(r, c));
                }
            }

            int targetClusters = Mathf.Clamp(occupied.Count / 14, colorCount * 2, 72);
            Queue<GridPosition> frontier = new Queue<GridPosition>();
            List<GridPosition> neighbors = new List<GridPosition>(6);

            for (int i = 0; i < targetClusters && occupied.Count > 0; i++)
            {
                GridPosition seed = occupied[rng.Next(occupied.Count)];
                if (cells[seed.Row, seed.Col] >= 0)
                    continue;

                cells[seed.Row, seed.Col] = rng.Next(colorCount);
                frontier.Enqueue(seed);
            }

            // 区域向外扩张，形成自然的成片颜色团块
            while (frontier.Count > 0)
            {
                GridPosition cur = frontier.Dequeue();
                int colVal = cells[cur.Row, cur.Col];
                HexGridNeighbor.GetNeighbors(cur, neighbors, 0);

                for (int i = 0; i < neighbors.Count; i++)
                {
                    GridPosition n = neighbors[i];
                    if (n.Row < 0 || n.Row >= height || n.Col < 0 || n.Col >= width)
                        continue;
                    if (cells[n.Row, n.Col] >= 0)
                        continue;
                    if (!IsInOccupiedPattern(n.Row, n.Col, width, height, patternType))
                        continue;

                    cells[n.Row, n.Col] = colVal;
                    frontier.Enqueue(n);
                }
            }

            // 兜底填满未覆盖到的有效格，并吸收孤立单色点
            for (int i = 0; i < occupied.Count; i++)
            {
                GridPosition p = occupied[i];
                if (cells[p.Row, p.Col] < 0)
                    cells[p.Row, p.Col] = rng.Next(colorCount);
            }

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < occupied.Count; i++)
                {
                    GridPosition p = occupied[i];
                    int curColor = cells[p.Row, p.Col];
                    HexGridNeighbor.GetNeighbors(p, neighbors, 0);

                    int sameCount = 0;
                    int bestNeighborColor = curColor;
                    int bestCount = 0;
                    for (int nIdx = 0; nIdx < neighbors.Count; nIdx++)
                    {
                        GridPosition n = neighbors[nIdx];
                        if (n.Row < 0 || n.Row >= height || n.Col < 0 || n.Col >= width)
                            continue;
                        int nc = cells[n.Row, n.Col];
                        if (nc < 0)
                            continue;
                        if (nc == curColor)
                            sameCount++;

                        int cnt = 0;
                        for (int k = 0; k < neighbors.Count; k++)
                        {
                            GridPosition n2 = neighbors[k];
                            if (n2.Row >= 0 && n2.Row < height && n2.Col >= 0 && n2.Col < width &&
                                cells[n2.Row, n2.Col] == nc)
                                cnt++;
                        }
                        if (cnt > bestCount)
                        {
                            bestCount = cnt;
                            bestNeighborColor = nc;
                        }
                    }

                    if (sameCount <= 1 && bestCount >= 2)
                        cells[p.Row, p.Col] = bestNeighborColor;
                }
            }

            List<int> flat = new List<int>(width * height);
            for (int r = 0; r < height; r++)
                for (int c = 0; c < width; c++)
                    flat.Add(cells[r, c]);

            return new LevelJsonData
            {
                width = width,
                height = height,
                shotCount = 0, // 0 表示加载时由 LevelShotCalculator 自动按球阵估算弹药数
                grid = flat
            };
        }

        private static bool IsInOccupiedPattern(int r, int c, int width, int height, int patternType)
        {
            if (patternType == 1 && r > height - 10)
            {
                float centerDist = Mathf.Abs(c - (width - 1) * 0.5f);
                return centerDist <= (height - r) * 1.15f + 1.5f;
            }

            if (patternType == 2 && r > 4 && r < height - 4)
            {
                bool midGap = Mathf.Abs(c - (width - 1) * 0.5f) < 1.6f && ((r / 5) % 2 == 1);
                return !midGap;
            }

            return true;
        }

        private bool TryParseLevelNumber(string levelName, out int number)
        {
            number = 1;
            if (string.IsNullOrEmpty(levelName))
                return false;

            string suffix = !string.IsNullOrEmpty(levelFilePrefix) && levelName.StartsWith(levelFilePrefix)
                ? levelName.Substring(levelFilePrefix.Length)
                : levelName;

            return int.TryParse(suffix, out number) && number >= 1;
        }
    }
}
