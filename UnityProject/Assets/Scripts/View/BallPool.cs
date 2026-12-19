
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallPool : MonoBehaviour
    {
        [SerializeField] private BallView prefab;
        [SerializeField] private Transform inactiveRoot;
        [SerializeField] private BallColorConfig colorConfig;

        // 新增：掉落管理器引用
        [SerializeField] private BallDetachManager detachManager;

        private static Material _sharedStoneMaterial;
        private Queue<BallView> pool = new Queue<BallView>();

        private void Awake()
        {
            if (inactiveRoot == null)
                inactiveRoot = transform;

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();
        }

        public BallView Get(int colorIndex)
        {
            BallView view = null;

            while (pool.Count > 0)
            {
                view = pool.Dequeue();

                if (view != null)
                    break;
            }

            if (view == null)
            {
                if (prefab == null)
                    return null;

                view = Instantiate(prefab);
                view.gameObject.SetActive(true);
                view.transform.SetParent(inactiveRoot, false);
            }

            view.gameObject.SetActive(true);
            view.transform.SetParent(null, false);
            // 重新生成时恢复 GridBall Layer
            int gridLayer = LayerMask.NameToLayer("GridBall");

            if (gridLayer == -1)
            {
                Debug.LogError("没有找到 GridBall Layer！");
            }
            else
            {
                SetLayerRecursively(view.gameObject, gridLayer);
            }

            // 不销毁组件，只重置状态
            ProjectileController proj =
                view.GetComponent<ProjectileController>();

            if (proj != null)
            {
                proj.StopProjectile();
                proj.enabled = false;
            }

            BallFallController fall =
                view.GetComponent<BallFallController>();

            if (fall != null)
            {
                fall.ResetForPool();
            }

            // 重置刚体状态（含 ContinuousDynamic -> Discrete 复位）
            view.ResetBodyToKinematic(true);

            // 重置碰撞体
            Collider col = view.GetComponent<Collider>();

            if (col != null)
                col.enabled = true;

            // 应用颜色（石头球走专用哑光石材 + 裂纹贴图）
            Material mat = null;
            bool isStone = colorIndex == BallView.StoneColorIndex;

            if (isStone)
            {
                mat = ResolveStoneMaterial();
            }
            else if (colorConfig != null &&
                colorIndex >= 0 &&
                colorConfig.colors.Count > colorIndex)
            {
                mat = colorConfig.colors[colorIndex].material;
            }

            view.Initialize(colorIndex, mat);
            view.SetLocked(false);
            view.SetStone(isStone);
            view.transform.localScale = Vector3.one;

            return view;
        }

        private static Material ResolveStoneMaterial()
        {
            if (_sharedStoneMaterial == null)
                _sharedStoneMaterial = Resources.Load<Material>("Marble_Stone");
            return _sharedStoneMaterial;
        }

        /// <summary>
        /// 重新给已存在的球（如等待队列中的球）应用颜色配置。
        /// </summary>
        public bool TryApplyColor(BallView view, int colorIndex)
        {
            if (view == null ||
                colorIndex < 0 ||
                colorConfig == null ||
                colorIndex >= colorConfig.colors.Count)
            {
                return false;
            }

            Material mat = colorConfig.colors[colorIndex].material;
            view.Initialize(colorIndex, mat);
            return true;
        }
        private void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;

            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        /// <summary>
        /// 按颜色索引取该颜色的代表色。
        /// 直接读 BallColorConfig 里材质的 _Color，
        /// 保证瞄准线、UI 等外部表现和球体颜色完全一致。
        /// </summary>
        public bool TryGetColorOfType(int colorIndex, out Color color)
        {
            color = Color.white;

            if (colorIndex < 0 ||
                colorConfig == null ||
                colorIndex >= colorConfig.colors.Count)
            {
                return false;
            }

            Material mat = colorConfig.colors[colorIndex].material;

            if (mat == null)
                return false;

            // Standard / URP 的主色属性名不同，两个都尝试
            if (mat.HasProperty("_Color"))
                color = mat.GetColor("_Color");
            else if (mat.HasProperty("_BaseColor"))
                color = mat.GetColor("_BaseColor");
            else
                color = mat.color;

            return true;
        }
        public void Release(BallView view)
        {
            if (view == null)
            {
                Debug.LogError("Release传入null BallView");
                return;
            }

            if (view.IsReleased)
            {
                Debug.LogWarning(
                    $"重复Release拦截 {view.name} 已标记Released，跳过"
                );

                return;
            }

            view.MarkReleased();
            view.ClearGridPosition();

            ProjectileController proj =
                view.GetComponent<ProjectileController>();

            if (proj != null)
            {
                proj.StopProjectile();
                proj.enabled = false;
            }

            BallFallController fall =
                view.GetComponent<BallFallController>();

            if (fall != null)
            {
                fall.ResetForPool();
            }

            // 重置刚体：入池的球统一冻结并恢复 Discrete 碰撞模式
            view.ResetBodyToKinematic(true);

            view.gameObject.SetActive(false);
            view.transform.SetParent(inactiveRoot, false);
            view.transform.localScale = Vector3.one;

            // 原有对象池回收逻辑
            pool.Enqueue(view);

            // 新增：真正入池后，再通知掉落管理器
            if (detachManager != null)
            {
                detachManager.NotifyBallReleased(view);
            }
        }
    }
}
