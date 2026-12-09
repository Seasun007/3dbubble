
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
            Debug.Log($"[LoadLevel] 开始, 场景球数={FindObjectsOfType<BallView>().Length}, frame={Time.frameCount}");

            // ...原有加载

            Debug.Log($"[LoadLevel] 结束, 场景球数={FindObjectsOfType<BallView>().Length}, frame={Time.frameCount}");

            Debug.Log($"[LevelManager] LoadLevel 被调用 level={levelName} 帧={Time.frameCount} instanceId={GetInstanceID()}", this);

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

                    if (colorIndex >= 0)
                    {
                        BallView ball = pool.Get(colorIndex);
                        ball.transform.localScale = Vector3.one * ballScale;
                        grid.TryPlaceBall(ball, new GridPosition(r, c));
                    }
                }
            }

            // 改为 int 索引，0代表默认第一种颜色
            launcher.OnRoundResolved();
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

            // 2. 重置发射器
            if (launcher != null)
                launcher.ResetForRestart();

            // 3. 清理旧球阵
            if (grid != null)
                grid.ClearBalls(pool);

            // 4. 使用原来的关卡加载方法重新生成
            LoadLevel(jsonFileName);

            Debug.Log("[LevelManager] 关卡重新开始完成");
        }
    }
}
