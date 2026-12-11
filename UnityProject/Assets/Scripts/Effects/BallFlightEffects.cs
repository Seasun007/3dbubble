using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>碰撞特效的种类，决定环的大小、时长和火花密度。</summary>
    public enum BallImpactKind
    {
        /// <summary>侧墙反弹：沿墙内法线扇形喷射少量火花。</summary>
        Wall,
        /// <summary>奖励球反弹：金色、更密、更久。</summary>
        Bonus,
        /// <summary>普通球落地吸附：一圈放射火花。</summary>
        Land
    }

    /// <summary>
    /// 发射球「飞行 / 碰撞」特效总控。
    ///
    /// 全部特效烘进一张动态 Mesh 的顶点色里，一次提交画完：
    ///   · 发光拖尾 —— 跟随球心的双层渐细渐隐光带 + 沿线小亮点
    ///   · 冲击光环 —— 碰撞瞬间出现并向外扩散、变细、淡出
    ///   · 中心闪光 —— 碰撞前段的短促亮点
    ///   · 放射火花 —— 撞墙时沿内法线扇形喷射，落地时整圈散开
    ///
    /// 刻意不依赖任何预制体、贴图或 ParticleSystem 资源：
    /// 材质用内置 Sprites/Default（自带顶点色 + 透明混合），
    /// renderQueue=3000 / ZWrite=0 保证画在不透明球体之后不被遮挡。
    /// 第一次被 ProjectileController 调用时自动创建自己的 GameObject，
    /// 因此无需改动场景 YAML；特效状态也完全独立于球的对象池复用。
    /// </summary>
    public class BallFlightEffects : MonoBehaviour
    {
        private const int RingSegments = 24;
        private const int SparkSegments = 8;
        private const int InitialCapacity = 4096;
        private const int MaxImpacts = 12;
        private const string RuntimeMaterialName = "BallFxMaterial(Runtime)";

        [Header("Trail")]
        [Tooltip("拖尾保留时长（秒），按时间剔除旧点，与帧率无关")]
        [SerializeField, Min(0.05f)] private float trailDuration = 0.26f;

        [Tooltip("球停下后拖尾整体淡出的时长")]
        [SerializeField, Min(0f)] private float trailFadeDuration = 0.18f;

        [Tooltip("拖尾最大宽度相对球半径的倍数")]
        [SerializeField, Range(0.1f, 2f)] private float trailWidthScale = 0.72f;

        [SerializeField, Range(0f, 1f)] private float trailAlpha = 0.8f;

        [Tooltip("拖尾点数上限，防止低帧率下无限增长")]
        [SerializeField, Min(2)] private int maxTrailPoints = 24;

        [Header("Impact")]
        [Tooltip("一次冲击特效的基础时长（秒）")]
        [SerializeField, Min(0.05f)] private float impactDuration = 0.32f;

        [Tooltip("扩散环半径相对球半径的倍数")]
        [SerializeField, Range(0.5f, 3f)] private float impactRadiusScale = 1.35f;

        [SerializeField, Range(0.02f, 0.5f)] private float impactRingThicknessScale = 0.14f;

        [SerializeField, Range(0.02f, 0.5f)] private float sparkSizeScale = 0.14f;

        [SerializeField, Range(2, 16)] private int sparkCount = 7;

        [Tooltip("奖励球反弹时火花/光环使用的金色")]
        [SerializeField] private Color bonusColor = new Color(1f, 0.82f, 0.25f, 1f);

        [Header("Render")]
        [Tooltip("留空则自动使用内置 Sprites/Default（支持顶点色）")]
        [SerializeField] private Material fxMaterial;

        private static BallFlightEffects instance;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh mesh;

        private readonly List<Vector3> vertices = new List<Vector3>(InitialCapacity);
        private readonly List<Color> colors = new List<Color>(InitialCapacity);
        private readonly List<int> triangles = new List<int>(InitialCapacity * 3);

        private struct TrailPoint
        {
            public Vector3 position;
            public float time;
        }

        private struct Impact
        {
            public Vector3 position;
            public Vector2 normal;
            public Color color;
            public float startTime;
            public float duration;
            public float radius;
            public bool directional;
            public int sparks;
        }

        private readonly List<TrailPoint> trail = new List<TrailPoint>(32);
        private readonly List<Impact> impacts = new List<Impact>(MaxImpacts);

        private bool trailActive;
        private float trailEndTime;
        private Color trailColor = Color.white;
        private float ballRadius = 0.4f;

        /// <summary>取得全局特效实例，不存在时自动创建。</summary>
        public static BallFlightEffects Get()
        {
            if (instance == null)
                instance = FindObjectOfType<BallFlightEffects>();

            if (instance == null)
            {
                GameObject go = new GameObject("BallFlightEffects(Auto)");
                instance = go.AddComponent<BallFlightEffects>();
            }

            return instance;
        }

        private void Awake()
        {
            if (instance == null)
                instance = this;

            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();

            if (meshFilter == null)
                meshFilter = gameObject.AddComponent<MeshFilter>();

            if (meshRenderer == null)
                meshRenderer = gameObject.AddComponent<MeshRenderer>();

            mesh = new Mesh();
            mesh.name = "BallFlightEffects";
            mesh.MarkDynamic();
            meshFilter.sharedMesh = mesh;

            if (fxMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");

                if (shader != null)
                {
                    fxMaterial = new Material(shader);
                    fxMaterial.name = RuntimeMaterialName;
                    fxMaterial.renderQueue = 3000;

                    if (fxMaterial.HasProperty("_ZWrite"))
                        fxMaterial.SetInt("_ZWrite", 0);
                }
                else
                {
                    Debug.LogWarning(
                        "[BallFlightEffects] 找不到 Sprites/Default，飞行特效可能不可见。");
                }
            }

            if (fxMaterial != null)
                meshRenderer.sharedMaterial = fxMaterial;

            meshRenderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;

            meshRenderer.receiveShadows = false;
            meshRenderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;

            if (mesh != null)
                Destroy(mesh);

            // 只销毁运行时自建的材质，避免误删项目资源
            if (fxMaterial != null &&
                fxMaterial.name == RuntimeMaterialName)
            {
                Destroy(fxMaterial);
            }
        }

        // --------------------------------------------------------------
        // 对外接口
        // --------------------------------------------------------------

        /// <summary>开始一次飞行的拖尾，颜色取当前发射球的代表色。</summary>
        public void BeginTrail(Color color, float radius)
        {
            float safeRadius = Mathf.Max(0.05f, radius);
            ballRadius = safeRadius;

            Color c = Brighten(color, 0.35f);
            c.a = 1f;
            trailColor = c;

            trail.Clear();
            trailActive = true;
            trailEndTime = Time.time;
        }

        /// <summary>飞行中由 ProjectileController 每帧推进球心位置。</summary>
        public void PushTrailPoint(Vector3 position)
        {
            if (!trailActive)
                return;

            if (trail.Count > 0)
            {
                Vector3 last = trail[trail.Count - 1].position;

                // 太近的点不记，避免原地堆点导致法线抖动
                if ((position - last).sqrMagnitude < 0.0004f)
                    return;
            }

            TrailPoint point = new TrailPoint();
            point.position = position;
            point.time = Time.time;
            trail.Add(point);

            if (trail.Count > maxTrailPoints)
            {
                trail.RemoveRange(0, trail.Count - maxTrailPoints);
            }
        }

        /// <summary>球停下 / 入池时结束拖尾，残留部分短暂淡出而不是瞬间消失。</summary>
        public void EndTrail()
        {
            if (!trailActive)
                return;

            trailActive = false;
            trailEndTime = Time.time;
        }

        /// <summary>播放一次碰撞特效。</summary>
        /// <param name="position">世界坐标碰撞点</param>
        /// <param name="normal">碰撞面的内法线（用于定向喷射火花）</param>
        /// <param name="color">基础颜色，通常传发射球颜色</param>
        /// <param name="kind">碰撞种类</param>
        public void PlayImpact(
            Vector3 position,
            Vector2 normal,
            Color color,
            BallImpactKind kind)
        {
            if (impacts.Count >= MaxImpacts)
                impacts.RemoveAt(0);

            Impact imp = new Impact();
            imp.position = position;

            if (normal.sqrMagnitude > 0.0001f)
                imp.normal = normal.normalized;
            else
                imp.normal = Vector2.up;

            imp.startTime = Time.time;
            imp.radius = ballRadius;
            imp.directional = kind != BallImpactKind.Land;

            Color c = Brighten(color, 0.2f);
            c.a = 1f;

            switch (kind)
            {
                case BallImpactKind.Wall:
                    imp.duration = impactDuration * 0.7f;
                    imp.sparks = Mathf.Max(3, sparkCount - 2);
                    imp.color = c;
                    break;

                case BallImpactKind.Bonus:
                    imp.duration = impactDuration * 1.15f;
                    imp.sparks = sparkCount + 3;
                    imp.color = bonusColor;
                    break;

                default:
                    imp.duration = impactDuration;
                    imp.sparks = sparkCount;
                    imp.color = c;
                    break;
            }

            impacts.Add(imp);
        }

        /// <summary>重开关卡等场合，一次性清掉所有残留特效。</summary>
        public void ClearAll()
        {
            trail.Clear();
            impacts.Clear();
            trailActive = false;
            trailEndTime = Time.time;
        }

        // --------------------------------------------------------------
        // 每帧重建
        // --------------------------------------------------------------

        private void Update()
        {
            float now = Time.time;

            PruneTrail(now);
            PruneImpacts(now);

            vertices.Clear();
            colors.Clear();
            triangles.Clear();

            DrawTrail(now);
            DrawImpacts(now);

            Flush();
        }

        private void PruneTrail(float now)
        {
            if (!trailActive &&
                trail.Count > 0 &&
                now - trailEndTime > trailFadeDuration)
            {
                trail.Clear();
                return;
            }

            int removeCount = 0;

            while (removeCount < trail.Count &&
                   now - trail[removeCount].time > trailDuration)
            {
                removeCount++;
            }

            if (removeCount > 0)
                trail.RemoveRange(0, removeCount);
        }

        private void PruneImpacts(float now)
        {
            for (int i = impacts.Count - 1; i >= 0; i--)
            {
                if (now - impacts[i].startTime >= impacts[i].duration)
                    impacts.RemoveAt(i);
            }
        }

        private void DrawTrail(float now)
        {
            int count = trail.Count;

            if (count < 2)
                return;

            float fade = 1f;

            if (!trailActive)
            {
                fade = Mathf.Clamp01(
                    1f - (now - trailEndTime) /
                    Mathf.Max(0.01f, trailFadeDuration));
            }

            if (fade <= 0f)
                return;

            float maxWidth = ballRadius * trailWidthScale;

            // 双层：外层宽而淡做光晕，内层窄而亮做核心
            DrawTrailLayer(count, maxWidth * 1.7f, trailAlpha * 0.32f * fade);
            DrawTrailLayer(count, maxWidth, trailAlpha * fade);

            // 沿拖尾撒几个亮点，增加卡通颗粒感
            Color dotColor = Brighten(trailColor, 0.55f);

            for (int i = 2; i < count; i += 3)
            {
                float t = (float)i / (count - 1);
                dotColor.a = trailAlpha * t * fade * 0.8f;

                AddDot(
                    trail[i].position,
                    ballRadius * 0.09f * t,
                    dotColor,
                    SparkSegments);
            }
        }

        private void DrawTrailLayer(int count, float maxWidth, float alpha)
        {
            for (int i = 0; i < count - 1; i++)
            {
                float t0 = (float)i / (count - 1);
                float t1 = (float)(i + 1) / (count - 1);

                Vector3 n0 = TrailNormal(i, count);
                Vector3 n1 = TrailNormal(i + 1, count);

                Vector3 p0 = trail[i].position;
                Vector3 p1 = trail[i + 1].position;

                float w0 = maxWidth * t0 * 0.5f;
                float w1 = maxWidth * t1 * 0.5f;

                Color c0 = trailColor;
                c0.a = alpha * t0;

                Color c1 = trailColor;
                c1.a = alpha * t1;

                // 顶点顺序：左0 / 右0 / 右1 / 左1
                AddQuad(
                    p0 + n0 * w0,
                    p0 - n0 * w0,
                    p1 - n1 * w1,
                    p1 + n1 * w1,
                    c0, c0, c1, c1);
            }
        }

        /// <summary>取拖尾上某点的横向法线，拐角处用前后点平均避免带子裂开。</summary>
        private Vector3 TrailNormal(int index, int count)
        {
            Vector3 d;

            if (index == 0)
                d = trail[1].position - trail[0].position;
            else if (index == count - 1)
                d = trail[count - 1].position - trail[count - 2].position;
            else
                d = trail[index + 1].position - trail[index - 1].position;

            d.z = 0f;

            if (d.sqrMagnitude < 0.000001f)
                d = Vector3.right;
            else
                d.Normalize();

            return new Vector3(-d.y, d.x, 0f);
        }

        private void DrawImpacts(float now)
        {
            for (int k = 0; k < impacts.Count; k++)
            {
                Impact imp = impacts[k];

                float t = Mathf.Clamp01(
                    (now - imp.startTime) /
                    Mathf.Max(0.01f, imp.duration));

                float fade = Mathf.Pow(1f - t, 1.4f);

                if (fade <= 0f)
                    continue;

                float ringRadius =
                    imp.radius * impactRadiusScale *
                    (0.35f + 1.15f * t);

                float thickness =
                    imp.radius * impactRingThicknessScale *
                    (1f - 0.6f * t);

                Color ringColor = imp.color;
                ringColor.a = fade;

                AddRing(
                    imp.position,
                    ringRadius,
                    Mathf.Max(0.005f, thickness),
                    ringColor,
                    RingSegments);

                // 碰撞瞬间中心闪光
                if (t < 0.45f)
                {
                    float flash = 1f - t / 0.45f;

                    Color flashColor = Brighten(imp.color, 0.6f);
                    flashColor.a = flash * 0.8f;

                    AddDot(
                        imp.position,
                        imp.radius * 0.45f * flash,
                        flashColor,
                        SparkSegments);
                }

                DrawSparks(imp, t, fade);
            }
        }

        private void DrawSparks(Impact imp, float t, float fade)
        {
            float baseAngle = imp.directional
                ? Mathf.Atan2(imp.normal.y, imp.normal.x)
                : 0f;

            // 定向喷射为扇形，落地为整圈
            float spread = imp.directional ? 1.15f : Mathf.PI * 2f;

            float travel = imp.radius *
                (0.3f + impactRadiusScale * 1.6f * t);

            float size = imp.radius * sparkSizeScale *
                (1f - 0.75f * t);

            Color sparkColor = Brighten(imp.color, 0.6f);
            sparkColor.a = fade * 0.9f;

            for (int i = 0; i < imp.sparks; i++)
            {
                float u = imp.sparks > 1
                    ? (float)i / (imp.sparks - 1)
                    : 0.5f;

                float angle = imp.directional
                    ? baseAngle + (u - 0.5f) * 2f * spread
                    : baseAngle + u * spread;

                // 确定性抖动，让火花不排得太整齐，又不依赖 Random 状态
                angle += Mathf.Sin(
                    i * 12.9898f + imp.startTime * 7.77f) * 0.16f;

                Vector3 dir = new Vector3(
                    Mathf.Cos(angle),
                    Mathf.Sin(angle),
                    0f);

                AddDot(
                    imp.position + dir * travel,
                    size,
                    sparkColor,
                    SparkSegments);
            }
        }

        private void Flush()
        {
            if (mesh == null)
                return;

            if (vertices.Count == 0)
            {
                if (meshRenderer.enabled)
                    meshRenderer.enabled = false;

                if (mesh.vertexCount > 0)
                    mesh.Clear();

                return;
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            meshRenderer.enabled = true;
        }

        // --------------------------------------------------------------
        // 几何写入
        // --------------------------------------------------------------

        private void AddRing(
            Vector3 center,
            float radius,
            float thickness,
            Color color,
            int segments)
        {
            if (radius <= 0f || thickness <= 0f)
                return;

            float inner = Mathf.Max(0f, radius - thickness * 0.5f);
            float outer = radius + thickness * 0.5f;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)i / segments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;

                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                Vector3 d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);

                AddQuad(
                    center + d0 * inner,
                    center + d0 * outer,
                    center + d1 * outer,
                    center + d1 * inner,
                    color);
            }
        }

        private void AddDot(
            Vector3 center,
            float radius,
            Color color,
            int segments)
        {
            if (radius <= 0f)
                return;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)i / segments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;

                Vector3 p1 = center +
                    new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius;

                Vector3 p2 = center +
                    new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;

                AddTriangle(center, p1, p2, color);
            }
        }

        private void AddQuad(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Color color)
        {
            AddQuad(p0, p1, p2, p3, color, color, color, color);
        }

        private void AddQuad(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Color c0,
            Color c1,
            Color c2,
            Color c3)
        {
            int baseIndex = vertices.Count;

            vertices.Add(p0);
            vertices.Add(p1);
            vertices.Add(p2);
            vertices.Add(p3);

            colors.Add(c0);
            colors.Add(c1);
            colors.Add(c2);
            colors.Add(c3);

            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 2);

            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex + 3);
        }

        private void AddTriangle(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Color color)
        {
            int baseIndex = vertices.Count;

            vertices.Add(p0);
            vertices.Add(p1);
            vertices.Add(p2);

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            triangles.Add(baseIndex + 0);
            triangles.Add(baseIndex + 1);
            triangles.Add(baseIndex + 2);
        }

        private static Color Brighten(Color c, float amount)
        {
            Color result = Color.Lerp(c, Color.white, amount);
            result.a = c.a;
            return result;
        }
    }
}
