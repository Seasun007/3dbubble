
using UnityEngine;

namespace HexBubble
{
    public class LevelManager : MonoBehaviour
    {
        [Header("JSON 文件 (在 Resources/Levels 下)")]
        public string jsonFileName = "Level_01";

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
        private void Start()
        {
            LoadLevel(jsonFileName);
        }

        public void LoadLevel(string levelName)
        {
            Debug.Log($"[LevelManager] LoadLevel 开始 level={levelName} 帧={Time.frameCount}");

            // 引用兜底，避免 Inspector 漏拖导致空引用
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

            string path = "Levels/" + levelName;
            TextAsset jsonAsset = Resources.Load<TextAsset>(path);

            if (jsonAsset == null)
            {
                Debug.LogError($"找不到 JSON: {path}");
                return;
            }

            LevelJsonData data = JsonUtility.FromJson<LevelJsonData>(jsonAsset.text);

            if (data == null) return;

            grid.InitializeDimensions(data.height, data.width);

            // 根据球体缩放计算网格间距
            float ballDiameter = ballScale;

            float spacing = ballDiameter * spacingMultiplier;

            layout.SetSpacing(spacing);

            for (int r = 0; r < data.height; r++)
            {
                for (int c = 0; c < data.width; c++)
                {
                    int colorIndex = data.GetCell(c, r);

                    if (colorIndex < 0)
                        continue;

                    BallView ball = pool.Get(colorIndex);

                    if (ball == null)
                    {
                        Debug.LogWarning(
                            $"[LevelManager] 颜色 {colorIndex} 没有可用球，检查 BallColorConfig 是否配齐。");

                        continue;
                    }

                    ball.transform.localScale = Vector3.one * ballScale;
                    grid.TryPlaceBall(ball, new GridPosition(r, c));
                }
            }

            // 改为 int 索引，0代表默认第一种颜色
            launcher.OnRoundResolved();

            // 新关卡的颜色分布变了，重算发射权重
            launcher.InvalidateColorCache();

            // 在球阵最上面（行 0 一侧）插入金色奖励行（数量由 BonusBallManager 的 Settings 控制）
            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            if (bonusManager != null)
                bonusManager.AppendBonusRows();

            Debug.Log($"[LevelManager] LoadLevel 完成 level={levelName} 球数={grid.CountBalls()}");
        }
        /// <summary>
        /// 重新开始当前关卡，不重新加载场景。
        /// </summary>
        public void RestartLevel()
        {
            Debug.Log("[LevelManager] 开始重新开始关卡");

            // 1. 清理正在掉落的球和等待操作
            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            if (detachManager != null)
                detachManager.ResetForRestart();

            // 1.5 重置胜负状态与奖励球演出
            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();

            if (gameFlow != null)
                gameFlow.ResetForRestart();

            // 2. 重置发射器
            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();

            if (launcher != null)
                launcher.ResetForRestart();

            // 3. 清理旧球阵
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (pool == null)
                pool = FindObjectOfType<BallPool>();

            if (grid != null)
                grid.ClearBalls(pool);

            // 4. 使用原来的关卡加载方法重新生成
            LoadLevel(jsonFileName);

            Debug.Log("[LevelManager] 关卡重新开始完成");
        }
    }
}
