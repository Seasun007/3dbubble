using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 瞄准辅助标记的渲染层。
    /// 只用一次 Mesh 提交画出所有标记，避免为每个碰撞点建 GameObject。
    ///
    /// 标记类型：
    ///   · 碰撞点圆环   —— 瞄准线每一次撞到球的位置
    ///   · 落点圆环     —— 预测轨迹最终停在的位置（更粗）
    ///   · 落点十字     —— 落点中心的准星，强调「球会停在这里」
    ///
    /// 依赖 MaterialPropertyBlock 无法区分单点颜色，
    /// 因此这里把颜色直接烘进顶点色，材质使用支持顶点色的 Sprites/Default。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class AimMarkRenderer : MonoBehaviour
    {
        /// <summary>圆环分段数，越大越圆。</summary>
        private const int RingSegments = 32;

        /// <summary>单个标记的顶点上限，预先扩容避免运行时反复分配。</summary>
        private const int InitialCapacity = 8192;

        [Header("Render")]
        [Tooltip("标记使用的材质。留空则自动使用内置 Sprites/Default（支持顶点色）")]
        [SerializeField] private Material markMaterial;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh mesh;

        private readonly List<Vector3> vertices = new List<Vector3>(InitialCapacity);
        private readonly List<Color> colors = new List<Color>(InitialCapacity);
        private readonly List<int> triangles = new List<int>(InitialCapacity * 3);

        /// <summary>
        /// 世界 → 本物体局部空间。
        /// 对外 API 一律接受世界坐标，但 Mesh 顶点还会被 transform 再变换一次，
        /// 所以写入前必须先反变换抵消（本物体挂在有位移的父级下）。
        /// </summary>
        private Matrix4x4 worldToLocal;

        private bool dirty;

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();

            // RequireComponent 正常会补齐，这里防御手工删组件的情况
            if (meshFilter == null)
                meshFilter = gameObject.AddComponent<MeshFilter>();

            if (meshRenderer == null)
                meshRenderer = gameObject.AddComponent<MeshRenderer>();

            mesh = new Mesh();
            mesh.name = "AimMarks";
            mesh.MarkDynamic();

            // 轨迹最长时点数可能很多，用 32 位索引避免超出 65535 顶点上限
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            meshFilter.sharedMesh = mesh;

            if (markMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");

                if (shader != null)
                {
                    markMaterial = new Material(shader);
                    markMaterial.name = "AimMarkMaterial(Runtime)";

                    // 走透明队列并关闭深度写入：
                    // 保证标记总是画在不透明球体之后，不会被球挡住。
                    markMaterial.renderQueue = 3000;

                    if (markMaterial.HasProperty("_ZWrite"))
                        markMaterial.SetInt("_ZWrite", 0);
                }
                else
                {
                    Debug.LogWarning(
                        "[AimMarkRenderer] 找不到 Sprites/Default，瞄准标记可能不可见。");
                }
            }

            if (markMaterial != null)
                meshRenderer.sharedMaterial = markMaterial;

            meshRenderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;

            meshRenderer.receiveShadows = false;

            worldToLocal = transform.worldToLocalMatrix;

            // 标记由脚本每帧重建，不做视锥剔除
            meshRenderer.enabled = false;
        }

        /// <summary>清空所有标记。</summary>
        public void Clear()
        {
            // 每帧刷新一次，物体被移动后标记依然对齐世界坐标
            worldToLocal = transform.worldToLocalMatrix;

            vertices.Clear();
            colors.Clear();
            triangles.Clear();
            dirty = true;
        }

        /// <summary>
        /// 添加一个碰撞点圆环。
        /// </summary>
        /// <param name="center">世界坐标圆心</param>
        /// <param name="radius">圆环半径（世界单位）</param>
        /// <param name="thickness">环宽（世界单位）</param>
        /// <param name="color">颜色</param>
        public void AddRing(
            Vector3 center,
            float radius,
            float thickness,
            Color color)
        {
            if (radius <= 0f || thickness <= 0f)
                return;

            float inner = Mathf.Max(0f, radius - thickness * 0.5f);
            float outer = radius + thickness * 0.5f;

            for (int i = 0; i < RingSegments; i++)
            {
                float a0 = (float)i / RingSegments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / RingSegments * Mathf.PI * 2f;

                Vector3 dir0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                Vector3 dir1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);

                // 内圈两点 + 外圈两点，拼成四边形
                Vector3 p0 = center + dir0 * inner;
                Vector3 p1 = center + dir0 * outer;
                Vector3 p2 = center + dir1 * outer;
                Vector3 p3 = center + dir1 * inner;

                AddQuad(p0, p1, p2, p3, color);
            }
        }

        /// <summary>
        /// 添加一个落点准星（十字 + 中心实心小圆）。
        /// </summary>
        public void AddCrosshair(
            Vector3 center,
            float radius,
            float thickness,
            Color color)
        {
            if (radius <= 0f)
                return;

            float half = thickness * 0.5f;

            // 横线
            AddQuad(
                center + new Vector3(-radius, -half, 0f),
                center + new Vector3(-radius, half, 0f),
                center + new Vector3(radius, half, 0f),
                center + new Vector3(radius, -half, 0f),
                color);

            // 竖线
            AddQuad(
                center + new Vector3(-half, -radius, 0f),
                center + new Vector3(half, -radius, 0f),
                center + new Vector3(half, radius, 0f),
                center + new Vector3(-half, radius, 0f),
                color);
        }

        /// <summary>
        /// 添加一段细直线（细四边形）。
        /// 和圆环/圆点一样烘进顶点色，不依赖 LineRenderer 或任何材质资产。
        /// </summary>
        public void AddLine(Vector3 p0, Vector3 p1, float width, Color color)
        {
            if (width <= 0f)
                return;

            Vector3 d = p1 - p0;
            d.z = 0f;

            if (d.sqrMagnitude < 0.00000001f)
                return;

            d.Normalize();

            Vector3 n = new Vector3(-d.y, d.x, 0f) * (width * 0.5f);

            AddQuad(p0 + n, p0 - n, p1 - n, p1 + n, color);
        }

        /// <summary>添加一个实心圆点，使用默认分段数。</summary>
        public void AddDot(Vector3 center, float radius, Color color)
        {
            AddDot(center, radius, color, RingSegments);
        }

        /// <summary>
        /// 添加一个实心圆点。
        /// 沿线的小点用较少的分段数即可，大点用较多分段数保持圆润。
        /// </summary>
        public void AddDot(Vector3 center, float radius, Color color, int segments)
        {
            if (radius <= 0f || segments < 3)
                return;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)i / segments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;

                Vector3 p0 = center;
                Vector3 p1 = center + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius;
                Vector3 p2 = center + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;

                AddTriangle(p0, p1, p2, color);
            }
        }

        /// <summary>
        /// 把本帧累积的标记提交到 GPU。
        /// 没有调用过任何 Add 时自动隐藏。
        /// </summary>
        public void Flush()
        {
            if (mesh == null)
                return;

            // 本帧没有任何新增顶点（含 Clear 之后没 Add 的情况）→ 隐藏
            if (vertices.Count == 0)
            {
                if (meshRenderer.enabled)
                    meshRenderer.enabled = false;

                if (mesh.vertexCount > 0)
                    mesh.Clear();

                dirty = false;
                return;
            }

            // 顶点没变化就不必重建网格，省掉每帧的 SetVertices 开销
            if (!dirty)
                return;

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            meshRenderer.enabled = true;
            dirty = false;
        }

        private void AddQuad(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Color color)
        {
            int baseIndex = vertices.Count;

            vertices.Add(worldToLocal.MultiplyPoint3x4(p0));
            vertices.Add(worldToLocal.MultiplyPoint3x4(p1));
            vertices.Add(worldToLocal.MultiplyPoint3x4(p2));
            vertices.Add(worldToLocal.MultiplyPoint3x4(p3));

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 2);

            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex + 3);

            dirty = true;
        }

        private void AddTriangle(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Color color)
        {
            int baseIndex = vertices.Count;

            vertices.Add(worldToLocal.MultiplyPoint3x4(p0));
            vertices.Add(worldToLocal.MultiplyPoint3x4(p1));
            vertices.Add(worldToLocal.MultiplyPoint3x4(p2));

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 2);

            dirty = true;
        }

        private void OnDestroy()
        {
            if (mesh != null)
                Destroy(mesh);

            // 只在运行时自建的材质才需要销毁，避免误删项目资源
            if (markMaterial != null &&
                markMaterial.name == "AimMarkMaterial(Runtime)")
            {
                Destroy(markMaterial);
            }
        }
    }
}
