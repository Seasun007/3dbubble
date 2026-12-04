using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    [RequireComponent(typeof(LineRenderer))]
    public class TrajectoryPredictor : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private LineRenderer line;

        [Header("Prediction")]
        [SerializeField] private float sampleDistance = 0.05f;
        [SerializeField] private int maxSamples = 600;

        [Header("Wall")]
        [SerializeField] private float minX = -14f;
        [SerializeField] private float maxX = 14f;
        [SerializeField] private bool bounceEnabled = true;
        [SerializeField] private int maxBounceCount = 3;

        [Header("Collision")]
        [SerializeField] private LayerMask ballLayers;

        private readonly List<Vector3> points =
            new List<Vector3>(256);

        private void Awake()
        {
            if (line == null)
                line = GetComponent<LineRenderer>();

            // 让贴图沿轨迹重复显示
            line.textureMode = LineTextureMode.Tile;

            // 让轨迹始终朝向摄像机
            line.alignment = LineAlignment.View;

            // 保留透明贴图效果
            line.startColor = Color.white;
            line.endColor = Color.white;

            Hide();
        }

        // 保留旧接口，方便其他脚本继续调用
        public void Show(Vector2 start, Vector2 direction)
        {
            Show(start, direction, 0.4f);
        }

        // 新接口：使用发射球的真实碰撞半径
        public void Show(
            Vector2 start,
            Vector2 direction,
            float projectileRadius)
        {
            if (planeController == null ||
                line == null ||
                direction.sqrMagnitude < 0.0001f)
            {
                Hide();
                return;
            }

            direction.Normalize();

            float radius = Mathf.Max(0.001f, projectileRadius);

            // 球心不能越过墙壁边界
            float safeMinX = minX + radius;
            float safeMaxX = maxX - radius;

            if (safeMinX >= safeMaxX)
            {
                Hide();
                return;
            }

            Vector2 position = start;
            int bounceCount = 0;

            points.Clear();
            int stopSample = -1;
            string stopReason = "达到最大采样次数";

            Vector3 startWorld =
                planeController.PlaneToWorld(position);

            points.Add(startWorld);

            for (int i = 0; i < maxSamples; i++)
            {
                Vector2 previousPosition = position;

                // 与实际发射使用同一个移动和反弹算法
                BallFlightSolver.Step(
                    ref position,
                    ref direction,
                    sampleDistance,
                    safeMinX,
                    safeMaxX,
                    bounceEnabled,
                    maxBounceCount,
                    ref bounceCount
                );

                Vector3 previousWorld =
                    planeController.PlaneToWorld(previousPosition);

                Vector3 nextWorld =
                    planeController.PlaneToWorld(position);

                Vector3 movement = nextWorld - previousWorld;
                float distance = movement.magnitude;

                if (distance <= 0.00001f)
                {
                    stopSample = i;
                    stopReason = "移动距离过小";
                    break;
                }

                Vector3 worldDirection = movement / distance;

                // 检测这一整段路径，而不是只检测终点
                RaycastHit[] hits = Physics.SphereCastAll(
                    previousWorld,
                    radius,
                    worldDirection,
                    distance,
                    ballLayers,
                    QueryTriggerInteraction.Ignore
                );

                bool foundGridBall = false;
                float nearestDistance = float.MaxValue;

                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider == null)
                        continue;

                    BallView ball =
                        hit.collider.GetComponentInParent<BallView>();

                    // 只检测真正属于球阵的球
                    if (ball == null || !ball.HasGridPosition)
                        continue;

                    if (hit.distance < nearestDistance)
                    {
                        nearestDistance = hit.distance;
                        foundGridBall = true;
                    }
                }

                if (foundGridBall)
                {
                    Vector3 contactCenter =
                        previousWorld +
                        worldDirection * nearestDistance;

                    points.Add(contactCenter);

                    stopSample = i;
                    stopReason = "提前碰撞到球阵";

                    break;
                }

                points.Add(nextWorld);

                // 防止预测线无限延伸
                if (i == maxSamples - 1)
                    break;
            }

            line.positionCount = points.Count;
            line.SetPositions(points.ToArray());
            float totalLength = 0f;

            for (int i = 1; i < points.Count; i++)
            {
                totalLength += Vector3.Distance(
                    points[i - 1],
                    points[i]
                );
            }

            
            line.enabled = points.Count > 1;
        }

        public void Hide()
        {
            if (line == null)
                return;

            line.positionCount = 0;
            line.enabled = false;
        }
    }
}