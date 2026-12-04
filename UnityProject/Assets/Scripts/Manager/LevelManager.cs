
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

            float ballSize = 1.0f;
            layout.SetSpacing(ballSize);

            for (int r = 0; r < data.height; r++)
            {
                for (int c = 0; c < data.width; c++)
                {
                    int colorIndex = data.GetCell(c, r);

                    if (colorIndex >= 0)
                    {
                        BallView ball = pool.Get(colorIndex);
                        ball.transform.localScale = Vector3.one * ballSize;
                        grid.TryPlaceBall(ball, new GridPosition(r, c));
                    }
                }
            }

            // 改为 int 索引，0代表默认第一种颜色
            launcher.OnRoundResolved();
        }
    }
}
