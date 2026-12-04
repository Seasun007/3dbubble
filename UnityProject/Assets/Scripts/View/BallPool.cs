using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallPool : MonoBehaviour
    {
        [SerializeField] private BallView prefab;
        [SerializeField] private Transform inactiveRoot;
        [SerializeField] private BallColorConfig colorConfig;
        private Queue<BallView> pool = new Queue<BallView>();

        private void Awake()
        {
            if (inactiveRoot == null) inactiveRoot = transform;
        }

        public BallView Get(int colorIndex)
        {
            BallView view = null;
            while (pool.Count > 0)
            {
                view = pool.Dequeue();
                if (view != null) break;
            }

            if (view == null)
            {
                if (prefab == null) return null;
                view = Instantiate(prefab);
                view.gameObject.SetActive(true);
                view.transform.SetParent(inactiveRoot, false);
            }

            view.gameObject.SetActive(true);
            view.transform.SetParent(null, false);

            // ★ 不销毁组件，只重置状态，避免 Destroy 延迟执行带来的不可预测性
            ProjectileController proj = view.GetComponent<ProjectileController>();
            if (proj != null)
            {
                proj.StopProjectile();   // 关闭组件 + 清 launched/resolved
                proj.enabled = false;
            }

            BallFallController fall = view.GetComponent<BallFallController>();
            if (fall != null)
            {
                fall.enabled = false;    // 只关组件，不 Destroy
                // 如果 BallFallController 有公开的重置方法，在这里调用；
                // 没有的话 OnDisable 里已经清了 isFalling 和 OnFallFinished
            }

            // 重置刚体状态
            if (view.Body != null)
            {
                view.Body.isKinematic = false;      // 先回到动态
                view.Body.velocity = Vector3.zero;
                view.Body.angularVelocity = Vector3.zero;
                view.Body.useGravity = false;
                view.Body.isKinematic = true;       // 再冻结（待发射/待放置状态）
            }

            // 重置碰撞体
            Collider col = view.GetComponent<Collider>();
            if (col != null) col.enabled = true;

            // 应用颜色
            Material mat = null;
            if (colorConfig != null && colorIndex >= 0 && colorConfig.colors.Count > colorIndex)
                mat = colorConfig.colors[colorIndex].material;

            view.Initialize(colorIndex, mat);
            view.transform.localScale = Vector3.one; // 恢复默认大小
            return view;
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
                Debug.LogWarning($"重复Release拦截 {view.name} 已标记Released，跳过");
                return;
            }


            view.MarkReleased();
            view.ClearGridPosition();

            // 重置刚体：入池的球统一冻结
            if (view.Body != null)
            {
                view.Body.isKinematic = false;
                view.Body.velocity = Vector3.zero;
                view.Body.angularVelocity = Vector3.zero;
                view.Body.useGravity = false;
                view.Body.isKinematic = true;
            }

            view.gameObject.SetActive(false);
            view.transform.SetParent(inactiveRoot, false);
            view.transform.localScale = Vector3.one; // 恢复默认大小
            pool.Enqueue(view);
        }
    }
}