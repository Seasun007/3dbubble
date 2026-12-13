using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 瞄准辅助线与落点预览的双通道程序化渲染层。
    ///
    /// 渲染架构（全程仅 2 个 DrawCall、热路径零 GC、无需任何外部贴图或材质资产）：
    ///   · 程序化 2x2 柔光纹理图集（256x256 RGBA32）：
    ///       [0] 柔和径向光球   [1] 璀璨四角星芒
    ///       [2] 丝滑羽化光带   [3] 晶莹高光气泡球（用于流动光珠与目标槽位虚影球）
    ///   · 通道 1（SoftAlpha 主体层）：保证在浅色木板上色彩饱满清晰、边缘柔滑。
    ///   · 通道 2（SoftAdditive 辉光层）：叠加白热核心、流光珍珠高光与旋转星芒。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class AimMarkRenderer : MonoBehaviour
    {
        private const int RingSegments = 32;
        private const int InitialCapacity = 4096;
        private const float AtlasPad = 4f / 256f;
        private const string AlphaMaterialName = "AimMarkAlpha(Runtime)";
        private const string AdditiveMaterialName = "AimMarkAdditive(Runtime)";

        public enum MarkTile : byte
        {
            SoftGlow = 0,
            StarSparkle = 1,
            SoftRibbon = 2,
            GhostBubble = 3
        }

        [Header("Render")]
        [Tooltip("可选自定义 Alpha 材质，留空则自动使用柔光着色器 + 程序化图集")]
        [SerializeField] private Material markMaterial;

        [Tooltip("可选自定义 Additive 材质，留空则自动使用叠加辉光着色器 + 程序化图集")]
        [SerializeField] private Material additiveMaterial;

        private sealed class MeshPass
        {
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Mesh mesh;
            public Material material;
            public bool ownsMaterial;

            public readonly List<Vector3> vertices = new List<Vector3>(InitialCapacity);
            public readonly List<Vector2> uvs = new List<Vector2>(InitialCapacity);
            public readonly List<Color> colors = new List<Color>(InitialCapacity);
            public readonly List<int> triangles = new List<int>(InitialCapacity * 3);

            public void Clear()
            {
                vertices.Clear();
                uvs.Clear();
                colors.Clear();
                triangles.Clear();
            }

            public void Flush()
            {
                if (mesh == null || renderer == null)
                    return;

                if (vertices.Count == 0)
                {
                    if (renderer.enabled)
                        renderer.enabled = false;

                    if (mesh.vertexCount > 0)
                        mesh.Clear();

                    return;
                }

                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();

                if (!renderer.enabled)
                    renderer.enabled = true;
            }

            public void Dispose()
            {
                if (mesh != null)
                    Object.Destroy(mesh);

                if (ownsMaterial && material != null)
                    Object.Destroy(material);
            }
        }

        private MeshPass alphaPass;
        private MeshPass additivePass;
        private Texture2D atlasTexture;

        /// <summary>世界 → 本物体局部空间矩阵，每帧 Clear 时刷新。</summary>
        private Matrix4x4 worldToLocal;
        private bool dirty;

        private void Awake()
        {
            atlasTexture = BuildProceduralAtlas();

            alphaPass = CreatePass(gameObject, "AimMarksAlpha", markMaterial, isAdditive: false);

            Transform addChild = transform.Find("AimMarksAdditivePass");
            GameObject addGo = addChild != null ? addChild.gameObject : new GameObject("AimMarksAdditivePass");
            addGo.transform.SetParent(transform, false);
            addGo.transform.localPosition = Vector3.zero;
            addGo.transform.localRotation = Quaternion.identity;
            addGo.transform.localScale = Vector3.one;

            additivePass = CreatePass(addGo, "AimMarksAdditive", additiveMaterial, isAdditive: true);

            worldToLocal = transform.worldToLocalMatrix;
        }

        private MeshPass CreatePass(GameObject host, string meshName, Material overrideMat, bool isAdditive)
        {
            MeshPass pass = new MeshPass();

            pass.filter = host.GetComponent<MeshFilter>();
            if (pass.filter == null)
                pass.filter = host.AddComponent<MeshFilter>();

            pass.renderer = host.GetComponent<MeshRenderer>();
            if (pass.renderer == null)
                pass.renderer = host.AddComponent<MeshRenderer>();

            pass.mesh = new Mesh();
            pass.mesh.name = meshName;
            pass.mesh.MarkDynamic();
            pass.mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            pass.filter.sharedMesh = pass.mesh;

            if (overrideMat != null)
            {
                pass.material = overrideMat;
                pass.ownsMaterial = false;
            }
            else
            {
                Shader shader = FindAimShader(isAdditive);
                if (shader != null)
                {
                    pass.material = new Material(shader);
                    pass.material.name = isAdditive ? AdditiveMaterialName : AlphaMaterialName;
                    pass.material.renderQueue = isAdditive ? 3008 : 3006;
                    pass.material.mainTexture = atlasTexture;

                    if (pass.material.HasProperty("_ZWrite"))
                        pass.material.SetInt("_ZWrite", 0);

                    pass.ownsMaterial = true;
                }
                else
                {
                    Debug.LogWarning("[AimMarkRenderer] 找不到可用透明着色器，瞄准标记可能不可见。");
                }
            }

            if (pass.material != null)
                pass.renderer.sharedMaterial = pass.material;

            pass.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pass.renderer.receiveShadows = false;
            pass.renderer.enabled = false;

            return pass;
        }

        private static Shader FindAimShader(bool isAdditive)
        {
            if (isAdditive)
            {
                Shader s = Shader.Find("HexBubble/VFX/SoftAdditive");
                if (s != null) return s;

                s = Shader.Find("Legacy Shaders/Particles/Additive");
                if (s != null) return s;

                s = Shader.Find("Mobile/Particles/Additive");
                if (s != null) return s;
            }
            else
            {
                Shader s = Shader.Find("HexBubble/VFX/SoftAlpha");
                if (s != null) return s;
            }

            return Shader.Find("Sprites/Default");
        }

        private static Texture2D BuildProceduralAtlas()
        {
            const int size = 256;
            const int half = size / 2;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.name = "AimMarkProceduralAtlas(Runtime)";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[size * size];

            for (int py = 0; py < size; py++)
            {
                int tileY = py < half ? 0 : 1;
                float ly = ((py - tileY * half) + 0.5f) / half;

                for (int px = 0; px < size; px++)
                {
                    int tileX = px < half ? 0 : 1;
                    float lx = ((px - tileX * half) + 0.5f) / half;

                    float alpha;
                    float rgbBoost = 1f;

                    if (tileX == 0 && tileY == 0)
                    {
                        // Tile 0: SoftGlow
                        float dx = (lx - 0.5f) * 2f;
                        float dy = (ly - 0.5f) * 2f;
                        float r2 = dx * dx + dy * dy;
                        float r = Mathf.Sqrt(r2);
                        float edge = Mathf.Clamp01(1f - Mathf.InverseLerp(0.75f, 0.98f, r));
                        alpha = (Mathf.Exp(-r2 * 9.0f) * 0.58f + Mathf.Exp(-r2 * 3.0f) * 0.62f) * edge;
                    }
                    else if (tileX == 1 && tileY == 0)
                    {
                        // Tile 1: StarSparkle
                        float dx = (lx - 0.5f) * 2f;
                        float dy = (ly - 0.5f) * 2f;
                        float ax = Mathf.Abs(dx);
                        float ay = Mathf.Abs(dy);
                        float r2 = dx * dx + dy * dy;
                        float r = Mathf.Sqrt(r2);
                        float edge = Mathf.Clamp01(1f - Mathf.InverseLerp(0.80f, 0.98f, r));

                        float rayH = Mathf.Exp(-ay * 17f) * Mathf.Exp(-ax * 2.5f);
                        float rayV = Mathf.Exp(-ax * 17f) * Mathf.Exp(-ay * 2.5f);
                        float core = Mathf.Exp(-r2 * 14f) * 0.85f;
                        float halo = Mathf.Exp(-r2 * 4.5f) * 0.24f;
                        alpha = Mathf.Clamp01((rayH + rayV + core + halo) * edge);
                    }
                    else if (tileX == 0 && tileY == 1)
                    {
                        // Tile 2: SoftRibbon（沿 V 中心亮、边缘丝滑羽化）
                        float vDist = Mathf.Abs(ly - 0.5f) * 2f;
                        float edge = Mathf.Clamp01(1f - Mathf.InverseLerp(0.84f, 0.98f, vDist));
                        float softBody = Mathf.Pow(Mathf.Clamp01(1f - vDist), 1.85f) * 0.70f;
                        float brightCore = Mathf.Exp(-vDist * vDist * 15f) * 0.58f;
                        alpha = Mathf.Clamp01((softBody + brightCore) * edge);
                    }
                    else
                    {
                        // Tile 3: GhostBubble（晶莹半透明虚影球 / 珍珠光珠）
                        float dx = (lx - 0.5f) * 2f;
                        float dy = (ly - 0.5f) * 2f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float inside = Mathf.Clamp01(1f - Mathf.InverseLerp(0.84f, 0.96f, r));

                        // 柔润内体 + 亮润外环 + 左上高光 + 右下反光弧
                        float body = inside * (0.28f + 0.18f * r * r);
                        float rim = Mathf.Exp(-Mathf.Pow((r - 0.79f) / 0.11f, 2f)) * 0.90f * inside;

                        float sx = dx + 0.30f;
                        float sy = dy - 0.32f;
                        float spec = Mathf.Exp(-(sx * sx + sy * sy) * 24f) * 0.95f;

                        float rx = dx - 0.28f;
                        float ry = dy + 0.32f;
                        float bounce = Mathf.Exp(-(rx * rx + ry * ry) * 16f) * 0.34f * inside;

                        alpha = Mathf.Clamp01(body + rim + spec + bounce);
                        rgbBoost = Mathf.Clamp01(0.88f + spec * 0.12f);
                    }

                    byte c = (byte)Mathf.RoundToInt(Mathf.Clamp01(rgbBoost) * 255f);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                    pixels[py * size + px] = new Color32(c, c, c, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static void GetTileUV(MarkTile tile, out float u0, out float v0, out float u1, out float v1)
        {
            int idx = (int)tile;
            int tx = idx & 1;
            int ty = (idx >> 1) & 1;

            u0 = tx * 0.5f + AtlasPad;
            u1 = (tx + 1) * 0.5f - AtlasPad;
            v0 = ty * 0.5f + AtlasPad;
            v1 = (ty + 1) * 0.5f - AtlasPad;
        }

        private MeshPass ResolvePass(bool additive) => additive ? additivePass : alphaPass;

        /// <summary>清空本帧所有标记。</summary>
        public void Clear()
        {
            worldToLocal = transform.worldToLocalMatrix;
            alphaPass?.Clear();
            additivePass?.Clear();
            dirty = true;
        }

        /// <summary>添加一个丝滑羽化的空心圆环。</summary>
        public void AddRing(
            Vector3 center,
            float radius,
            float thickness,
            Color color,
            bool additive = false,
            int segments = RingSegments)
        {
            if (radius <= 0f || thickness <= 0f || color.a <= 0.001f)
                return;

            MeshPass pass = ResolvePass(additive);
            if (pass == null)
                return;

            GetTileUV(MarkTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            float inner = Mathf.Max(0f, radius - thickness * 0.5f);
            float outer = radius + thickness * 0.5f;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)i / segments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;

                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                Vector3 d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);

                AddQuad(
                    pass,
                    center + d0 * inner,
                    center + d0 * outer,
                    center + d1 * outer,
                    center + d1 * inner,
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    color, color, color, color);
            }
        }

        /// <summary>添加一段圆弧（用于旋转虚线锁定框）。</summary>
        public void AddArc(
            Vector3 center,
            float radius,
            float thickness,
            float startAngleRad,
            float sweepAngleRad,
            Color color,
            bool additive = true,
            int segments = 8)
        {
            if (radius <= 0f || thickness <= 0f || segments < 1 || color.a <= 0.001f)
                return;

            MeshPass pass = ResolvePass(additive);
            if (pass == null)
                return;

            GetTileUV(MarkTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            float inner = Mathf.Max(0f, radius - thickness * 0.5f);
            float outer = radius + thickness * 0.5f;

            for (int i = 0; i < segments; i++)
            {
                float t0 = (float)i / segments;
                float t1 = (float)(i + 1) / segments;
                float a0 = startAngleRad + sweepAngleRad * t0;
                float a1 = startAngleRad + sweepAngleRad * t1;

                // 两端略微羽化淡出，让旋转弧段像流光刀弧一样精致
                float cap0 = Mathf.Sin(t0 * Mathf.PI);
                float cap1 = Mathf.Sin(t1 * Mathf.PI);
                Color c0 = color;
                c0.a = color.a * (0.25f + 0.75f * cap0);
                Color c1 = color;
                c1.a = color.a * (0.25f + 0.75f * cap1);

                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                Vector3 d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);

                AddQuad(
                    pass,
                    center + d0 * inner,
                    center + d0 * outer,
                    center + d1 * outer,
                    center + d1 * inner,
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    c0, c0, c1, c1);
            }
        }

        /// <summary>添加一个带柔光边缘的旋转精灵（光球 / 四角星 / 晶莹气泡）。</summary>
        public void AddSprite(
            Vector3 center,
            float diameter,
            float rotationRad,
            Color color,
            MarkTile tile,
            bool additive = false)
        {
            if (diameter <= 0f || color.a <= 0.001f)
                return;

            MeshPass pass = ResolvePass(additive);
            if (pass == null)
                return;

            float half = diameter * 0.5f;
            float cos = Mathf.Cos(rotationRad);
            float sin = Mathf.Sin(rotationRad);

            Vector3 right = new Vector3(cos, sin, 0f) * half;
            Vector3 up = new Vector3(-sin, cos, 0f) * half;

            GetTileUV(tile, out float u0, out float v0, out float u1, out float v1);

            AddQuad(
                pass,
                center - right - up,
                center - right + up,
                center + right + up,
                center + right - up,
                new Vector2(u0, v0),
                new Vector2(u0, v1),
                new Vector2(u1, v1),
                new Vector2(u1, v0),
                color, color, color, color);
        }

        /// <summary>添加一段双层丝滑发光引导线（Alpha 饱满彩底 + Additive 高亮流光芯）。</summary>
        public void AddGlowLine(
            Vector3 p0,
            Vector3 p1,
            float coreWidth,
            float glowWidth,
            Color coreColor,
            Color glowColor)
        {
            Vector3 d = p1 - p0;
            d.z = 0f;

            if (d.sqrMagnitude < 0.00000001f)
                return;

            d.Normalize();
            Vector3 perp = new Vector3(-d.y, d.x, 0f);

            GetTileUV(MarkTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            // 外层柔和彩晕（Alpha 层，浅色木板上清晰醒目）
            float halfGlow = Mathf.Max(0.01f, glowWidth * 0.5f);
            if (alphaPass != null && glowColor.a > 0.001f)
            {
                AddQuad(
                    alphaPass,
                    p0 + perp * halfGlow,
                    p0 - perp * halfGlow,
                    p1 - perp * halfGlow,
                    p1 + perp * halfGlow,
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    glowColor, glowColor, glowColor, glowColor);
            }

            // 内层高能亮芯（Additive 辉光层）
            float halfCore = Mathf.Max(0.005f, coreWidth * 0.5f);
            if (additivePass != null && coreColor.a > 0.001f)
            {
                AddQuad(
                    additivePass,
                    p0 + perp * halfCore,
                    p0 - perp * halfCore,
                    p1 - perp * halfCore,
                    p1 + perp * halfCore,
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    coreColor, coreColor, coreColor, coreColor);
            }
        }

        /// <summary>添加一段细直线（兼容旧接口）。</summary>
        public void AddLine(Vector3 p0, Vector3 p1, float width, Color color)
        {
            AddGlowLine(p0, p1, width, width * 1.8f, color, new Color(color.r, color.g, color.b, color.a * 0.35f));
        }

        /// <summary>添加十字准星（兼容旧接口，改用柔化光带绘制）。</summary>
        public void AddCrosshair(Vector3 center, float radius, float thickness, Color color)
        {
            if (radius <= 0f)
                return;

            AddGlowLine(
                center + new Vector3(-radius, 0f, 0f),
                center + new Vector3(radius, 0f, 0f),
                thickness,
                thickness * 2f,
                color,
                new Color(color.r, color.g, color.b, color.a * 0.35f));

            AddGlowLine(
                center + new Vector3(0f, -radius, 0f),
                center + new Vector3(0f, radius, 0f),
                thickness,
                thickness * 2f,
                color,
                new Color(color.r, color.g, color.b, color.a * 0.35f));
        }

        /// <summary>添加一个柔光圆点（兼容旧接口）。</summary>
        public void AddDot(Vector3 center, float radius, Color color)
        {
            AddSprite(center, radius * 2f, 0f, color, MarkTile.SoftGlow, additive: true);
        }

        /// <summary>添加一个柔光圆点（兼容旧接口）。</summary>
        public void AddDot(Vector3 center, float radius, Color color, int segments)
        {
            AddSprite(center, radius * 2f, 0f, color, MarkTile.SoftGlow, additive: true);
        }

        /// <summary>提交本帧双通道网格。</summary>
        public void Flush()
        {
            if (!dirty)
                return;

            alphaPass?.Flush();
            additivePass?.Flush();
            dirty = false;
        }

        private void AddQuad(
            MeshPass pass,
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Vector2 uv0,
            Vector2 uv1,
            Vector2 uv2,
            Vector2 uv3,
            Color c0,
            Color c1,
            Color c2,
            Color c3)
        {
            int baseIndex = pass.vertices.Count;

            pass.vertices.Add(worldToLocal.MultiplyPoint3x4(p0));
            pass.vertices.Add(worldToLocal.MultiplyPoint3x4(p1));
            pass.vertices.Add(worldToLocal.MultiplyPoint3x4(p2));
            pass.vertices.Add(worldToLocal.MultiplyPoint3x4(p3));

            pass.uvs.Add(uv0);
            pass.uvs.Add(uv1);
            pass.uvs.Add(uv2);
            pass.uvs.Add(uv3);

            pass.colors.Add(c0);
            pass.colors.Add(c1);
            pass.colors.Add(c2);
            pass.colors.Add(c3);

            pass.triangles.Add(baseIndex + 0);
            pass.triangles.Add(baseIndex + 1);
            pass.triangles.Add(baseIndex + 2);

            pass.triangles.Add(baseIndex + 0);
            pass.triangles.Add(baseIndex + 2);
            pass.triangles.Add(baseIndex + 3);

            dirty = true;
        }

        private void OnDestroy()
        {
            alphaPass?.Dispose();
            additivePass?.Dispose();

            if (atlasTexture != null)
                Destroy(atlasTexture);
        }
    }
}
