using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>碰撞特效的种类，决定环的大小、时长、粒子形态和密度。</summary>
    public enum BallImpactKind
    {
        /// <summary>侧墙反弹：沿墙内法线扇形喷射锐利火花与余烬。</summary>
        Wall,
        /// <summary>奖励球反弹：金色双环冲击、旋转星芒与密集金星飞溅。</summary>
        Bonus,
        /// <summary>普通球落地吸附：柔和光环与整圈气泡火花。</summary>
        Land,
        /// <summary>发射出膛闪光与前向喷射星火。</summary>
        Muzzle,
        /// <summary>单球消除爆裂：中心白热闪光 + 双层羽化波 + 水晶气泡飞溅 + 旋转四角星。</summary>
        Pop,
        /// <summary>连锁大冲击波：双层错峰冲击波 + 八芒星爆闪 + 庆典星尘雨。</summary>
        Shockwave,
        /// <summary>磁吸落位锁定：收缩光环 + 能量引导流光 + 锁定星闪。</summary>
        Snap
    }

    /// <summary>
    /// 发射球「飞行拖尾 / 碰撞 / 消除」双通道程序化特效总控。
    ///
    /// 渲染架构（全程仅 2 个 DrawCall、热路径零 GC、无需任何外部贴图或预制体）：
    ///   · 程序化 2x2 柔光纹理图集（256x256 RGBA32，运行期自动生成）：
    ///       [0] 柔和径向光球   [1] 锐利四角星芒
    ///       [2] 羽化丝滑光带   [3] 高光透明气泡珠
    ///   · 通道 1（SoftAlpha 主体层）：保证在明亮木板背景上色彩饱满、边缘柔滑不生硬。
    ///   · 通道 2（SoftAdditive 辉光层）：叠加在主体之上，产生白热核心、星芒闪烁与爆发辉光。
    ///   · 真实物理粒子池：拖尾飘散星尘/微气泡、消除飞溅气泡珠、旋转星芒与速度拉伸火花。
    /// </summary>
    public class BallFlightEffects : MonoBehaviour
    {
        private const int RingSegments = 28;
        private const int InitialVertexCapacity = 8192;
        private const int MaxImpacts = 96;
        private const int MaxParticles = 640;
        private const int MaxChainArcs = 64;
        private const int MaxSubdividedTrail = 96;
        private const string AlphaMaterialName = "BallVfxAlpha(Runtime)";
        private const string AdditiveMaterialName = "BallVfxAdditive(Runtime)";

        // 2x2 图集内留 4px 安全边距，防止双线性过滤跨格渗色
        private const float AtlasPad = 4f / 256f;

        private enum AtlasTile : byte
        {
            SoftGlow = 0,     // 左下 (0,0)
            StarSparkle = 1,  // 右下 (1,0)
            SoftRibbon = 2,   // 左上 (0,1)
            BubbleDrop = 3    // 右上 (1,1)
        }

        [Header("Trail")]
        [Tooltip("拖尾保留时长（秒），按时间剔除旧点，与帧率无关")]
        [SerializeField, Min(0.05f)] private float trailDuration = 0.30f;

        [Tooltip("球停下后拖尾整体淡出的时长")]
        [SerializeField, Min(0f)] private float trailFadeDuration = 0.22f;

        [Tooltip("拖尾最大宽度相对球半径的倍数")]
        [SerializeField, Range(0.2f, 2.5f)] private float trailWidthScale = 1.35f;

        [SerializeField, Range(0f, 1f)] private float trailAlpha = 0.88f;

        [Tooltip("拖尾点数上限，防止低帧率下无限增长")]
        [SerializeField, Min(4)] private int maxTrailPoints = 36;

        [Tooltip("拖尾星尘粒子的生成间距（世界单位）")]
        [SerializeField, Min(0.08f)] private float trailParticleSpacing = 0.26f;

        [Header("Launch Visual Boost")]
        [Tooltip("发射后拖尾强化加粗提亮的持续时间（秒），与出膛加速期对齐")]
        [SerializeField, Min(0f)] private float launchTrailBoostDuration = 0.14f;

        [SerializeField, Range(0f, 0.8f)] private float launchTrailWidthBoost = 0.35f;

        [Header("Impact & Pop")]
        [Tooltip("一次冲击特效的基础时长（秒）")]
        [SerializeField, Min(0.05f)] private float impactDuration = 0.36f;

        [Tooltip("扩散环半径相对球半径的倍数")]
        [SerializeField, Range(0.5f, 3.5f)] private float impactRadiusScale = 1.55f;

        [SerializeField, Range(0.05f, 0.8f)] private float impactRingThicknessScale = 0.34f;

        [SerializeField, Range(0.02f, 0.5f)] private float sparkSizeScale = 0.16f;

        [SerializeField, Range(4, 20)] private int sparkCount = 8;

        [Tooltip("奖励球反弹时火花/光环使用的金色")]
        [SerializeField] private Color bonusColor = new Color(1f, 0.84f, 0.28f, 1f);

        [Header("Depth Offsets")]
        [Tooltip("拖尾沿 +Z 略微退后，让飞行中的 3D 球体稳稳压在彗尾前方")]
        [SerializeField] private float trailDepthOffset = 0.08f;

        [Tooltip("消除/碰撞辉光沿 -Z 略微前移，避免被 3D 球体前半球深度裁剪")]
        [SerializeField] private float impactDepthOffset = -0.54f;

        [Header("Render (Optional Override)")]
        [SerializeField] private Material alphaMaterialOverride;
        [SerializeField] private Material additiveMaterialOverride;

        private static BallFlightEffects instance;
        private static bool isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
            isQuitting = false;
        }

        public static BallFlightEffects TryGet()
        {
            return instance;
        }

        // 通道 1：柔和色彩主体层 (Alpha Blend)
        private sealed class MeshPass
        {
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Mesh mesh;
            public Material material;
            public bool ownsMaterial;

            public readonly List<Vector3> vertices = new List<Vector3>(InitialVertexCapacity);
            public readonly List<Vector2> uvs = new List<Vector2>(InitialVertexCapacity);
            public readonly List<Color> colors = new List<Color>(InitialVertexCapacity);
            public readonly List<int> triangles = new List<int>(InitialVertexCapacity * 3);

            public void ClearBuffers()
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
                SafeDestroy(mesh);
                mesh = null;

                if (ownsMaterial)
                {
                    SafeDestroy(material);
                    material = null;
                }
            }
        }

        private MeshPass alphaPass;
        private MeshPass additivePass;
        private Texture2D atlasTexture;

        private struct TrailPoint
        {
            public Vector3 position;
            public float time;
        }

        private struct SmoothPoint
        {
            public Vector3 position;
            public float t;
            public float arcDist;
        }

        private struct Impact
        {
            public BallImpactKind kind;
            public Vector3 position;
            public Vector3 secondaryPosition;
            public Vector2 normal;
            public Color color;
            public float startTime;
            public float duration;
            public float radius;
            public float radiusMultiplier;
            public float spreadAngle;
            public float rotationSeed;
            public bool directional;
            public bool contracting;
            public int sparks;
        }

        private struct BurstParticle
        {
            public Vector3 position;
            public Vector3 velocity;
            public Color color;
            public float size;
            public float endSizeScale;
            public float rotation;
            public float angularSpeed;
            public float age;
            public float lifetime;
            public float drag;
            public float gravity;
            public float twinklePhase;
            public float stretch;
            public AtlasTile tile;
            public bool additive;
        }

        private struct ChainArc
        {
            public Vector3 from;
            public Vector3 to;
            public Color color;
            public float startTime;
            public float duration;
            public float width;
            public float jitterSeed;
            public float arcBend;
        }

        private readonly List<TrailPoint> trail = new List<TrailPoint>(48);
        private readonly List<SmoothPoint> smoothTrail = new List<SmoothPoint>(MaxSubdividedTrail);
        private readonly List<Impact> impacts = new List<Impact>(MaxImpacts);
        private readonly List<BurstParticle> particles = new List<BurstParticle>(MaxParticles);
        private readonly List<ChainArc> chainArcs = new List<ChainArc>(MaxChainArcs);

        private bool trailActive;
        private float trailStartTime;
        private float trailEndTime;
        private float trailEmitDistAccum;

        // 主发射球道具强化光环（彩虹球 / 追踪球 / 染色球）
        private PropType launcherAuraProp = PropType.None;
        private Vector3 launcherAuraPos;
        private float launcherAuraRadius = 0.4f;
        private Color launcherAuraColor = Color.white;
        private Color trailColor = Color.white;
        private Color trailRawColor = Color.white;
        private float ballRadius = 0.4f;
        private uint rngState = 0x9E3779B9u;

        /// <summary>取得全局特效实例，不存在时自动创建。</summary>
        public static BallFlightEffects Get()
        {
            if (instance == null)
                instance = FindObjectOfType<BallFlightEffects>();

            if (instance == null)
            {
                if (isQuitting || !Application.isPlaying)
                    return null;

                GameObject go = new GameObject("BallFlightEffects(Auto)");
                instance = go.AddComponent<BallFlightEffects>();
            }

            return instance;
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;
        }

        private void Awake()
        {
            if (instance == null)
                instance = this;

            atlasTexture = BuildProceduralAtlas();

            alphaPass = CreateMeshPass(
                gameObject,
                "BallVfxAlphaMesh",
                alphaMaterialOverride,
                isAdditive: false
            );

            Transform addChild = transform.Find("AdditivePass");
            GameObject addGo = addChild != null ? addChild.gameObject : new GameObject("AdditivePass");
            addGo.transform.SetParent(transform, false);
            addGo.transform.localPosition = Vector3.zero;
            addGo.transform.localRotation = Quaternion.identity;
            addGo.transform.localScale = Vector3.one;

            additivePass = CreateMeshPass(
                addGo,
                "BallVfxAdditiveMesh",
                additiveMaterialOverride,
                isAdditive: true
            );
        }

        private MeshPass CreateMeshPass(
            GameObject host,
            string meshName,
            Material overrideMat,
            bool isAdditive)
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
            pass.mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            pass.filter.sharedMesh = pass.mesh;

            if (overrideMat != null)
            {
                pass.material = overrideMat;
                pass.ownsMaterial = false;
            }
            else
            {
                Shader shader = FindVfxShader(isAdditive);
                if (shader != null)
                {
                    pass.material = new Material(shader);
                    pass.material.name = isAdditive ? AdditiveMaterialName : AlphaMaterialName;
                    pass.material.renderQueue = isAdditive ? 3012 : 3010;
                    pass.material.mainTexture = atlasTexture;

                    if (pass.material.HasProperty("_ZWrite"))
                        pass.material.SetInt("_ZWrite", 0);

                    pass.ownsMaterial = true;
                }
                else
                {
                    Debug.LogWarning("[BallFlightEffects] 找不到可用透明着色器，飞行特效可能不可见。");
                }
            }

            if (pass.material != null)
                pass.renderer.sharedMaterial = pass.material;

            pass.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pass.renderer.receiveShadows = false;
            pass.renderer.enabled = false;

            return pass;
        }

        private static Shader FindVfxShader(bool isAdditive)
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

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;

            alphaPass?.Dispose();
            additivePass?.Dispose();

            SafeDestroy(atlasTexture);
            atlasTexture = null;
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }

        // --------------------------------------------------------------
        // 程序化 2x2 柔光/星芒/光带/气泡 图集生成（启动执行一次）
        // --------------------------------------------------------------

        private static Texture2D BuildProceduralAtlas()
        {
            const int size = 256;
            const int half = size / 2;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.name = "BallVfxProceduralAtlas(Runtime)";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[size * size];

            for (int py = 0; py < size; py++)
            {
                int tileY = py < half ? 0 : 1;
                float ly = ((py - tileY * half) + 0.5f) / half; // 0..1

                for (int px = 0; px < size; px++)
                {
                    int tileX = px < half ? 0 : 1;
                    float lx = ((px - tileX * half) + 0.5f) / half; // 0..1

                    float alpha;
                    float rgbBoost = 1f;

                    if (tileX == 0 && tileY == 0)
                    {
                        // Tile 0: SoftGlow — 平滑径向柔光球
                        float dx = (lx - 0.5f) * 2f;
                        float dy = (ly - 0.5f) * 2f;
                        float r2 = dx * dx + dy * dy;
                        float r = Mathf.Sqrt(r2);
                        float edge = Mathf.Clamp01(1f - Mathf.InverseLerp(0.76f, 0.98f, r));
                        alpha = (Mathf.Exp(-r2 * 9.5f) * 0.58f + Mathf.Exp(-r2 * 3.1f) * 0.62f) * edge;
                    }
                    else if (tileX == 1 && tileY == 0)
                    {
                        // Tile 1: StarSparkle — 璀璨四角星芒 + 中心柔核
                        float dx = (lx - 0.5f) * 2f;
                        float dy = (ly - 0.5f) * 2f;
                        float ax = Mathf.Abs(dx);
                        float ay = Mathf.Abs(dy);
                        float r2 = dx * dx + dy * dy;
                        float r = Mathf.Sqrt(r2);
                        float edge = Mathf.Clamp01(1f - Mathf.InverseLerp(0.80f, 0.98f, r));

                        float rayH = Mathf.Exp(-ay * 17f) * Mathf.Exp(-ax * 2.4f);
                        float rayV = Mathf.Exp(-ax * 17f) * Mathf.Exp(-ay * 2.4f);
                        // 细微斜向辅助星芒，增加宝石闪耀感
                        float d1 = Mathf.Abs(dx + dy) * 0.7071f;
                        float d2 = Mathf.Abs(dx - dy) * 0.7071f;
                        float diag = (Mathf.Exp(-d1 * 20f) * Mathf.Exp(-d2 * 6.5f) +
                                      Mathf.Exp(-d2 * 20f) * Mathf.Exp(-d1 * 6.5f)) * 0.35f;
                        float core = Mathf.Exp(-r2 * 13f) * 0.85f;
                        float halo = Mathf.Exp(-r2 * 4.2f) * 0.22f;

                        alpha = Mathf.Clamp01((rayH + rayV + diag + core + halo) * edge);
                    }
                    else if (tileX == 0 && tileY == 1)
                    {
                        // Tile 2: SoftRibbon — 丝滑羽化光带（沿 U 连续，沿 V 中心亮边缘羽化）
                        float vDist = Mathf.Abs(ly - 0.5f) * 2f;
                        float edge = Mathf.Clamp01(1f - Mathf.InverseLerp(0.84f, 0.98f, vDist));
                        float softBody = Mathf.Pow(Mathf.Clamp01(1f - vDist), 1.85f) * 0.72f;
                        float brightCore = Mathf.Exp(-vDist * vDist * 14f) * 0.55f;
                        alpha = Mathf.Clamp01((softBody + brightCore) * edge);
                    }
                    else
                    {
                        // Tile 3: BubbleDrop — 晶莹高光小气泡珠
                        float dx = (lx - 0.5f) * 2f;
                        float dy = (ly - 0.5f) * 2f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float inside = Mathf.Clamp01(1f - Mathf.InverseLerp(0.84f, 0.95f, r));

                        // 通透气泡内体 + 清晰边缘轮廓 + 左上高光点 + 右下反光弧
                        float body = inside * (0.20f + 0.16f * r * r);
                        float rim = Mathf.Exp(-Mathf.Pow((r - 0.77f) / 0.13f, 2f)) * 0.88f * inside;

                        float sx = dx + 0.30f;
                        float sy = dy - 0.32f;
                        float spec = Mathf.Exp(-(sx * sx + sy * sy) * 26f) * 0.96f;

                        float rx = dx - 0.28f;
                        float ry = dy + 0.32f;
                        float bounceLight = Mathf.Exp(-(rx * rx + ry * ry) * 16f) * 0.35f * inside;

                        alpha = Mathf.Clamp01(body + rim + spec + bounceLight);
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

        private static void GetTileUV(AtlasTile tile, out float u0, out float v0, out float u1, out float v1)
        {
            int idx = (int)tile;
            int tx = idx & 1;
            int ty = (idx >> 1) & 1;

            u0 = tx * 0.5f + AtlasPad;
            u1 = (tx + 1) * 0.5f - AtlasPad;
            v0 = ty * 0.5f + AtlasPad;
            v1 = (ty + 1) * 0.5f - AtlasPad;
        }

        // --------------------------------------------------------------
        // 对外接口（100% 兼容原有调用点）
        // --------------------------------------------------------------

        /// <summary>开始一次飞行的拖尾，颜色取当前发射球的代表色。</summary>
        public void BeginTrail(Color color, float radius)
        {
            float safeRadius = Mathf.Max(0.05f, radius);
            ballRadius = safeRadius;

            trailRawColor = SaturateAndLift(color, 1.15f, 0.08f);
            trailRawColor.a = 1f;

            trailColor = Brighten(trailRawColor, 0.28f);
            trailColor.a = 1f;

            trail.Clear();
            trailActive = true;
            trailStartTime = Time.time;
            trailEndTime = Time.time;
            trailEmitDistAccum = 0f;
        }

        /// <summary>飞行中由 ProjectileController 持续推进球心位置。</summary>
        public void PushTrailPoint(Vector3 position)
        {
            if (!trailActive)
                return;

            if (trail.Count > 0)
            {
                Vector3 last = trail[trail.Count - 1].position;
                Vector3 delta = position - last;
                float distSqr = delta.sqrMagnitude;

                if (distSqr < 0.0004f)
                    return;

                float dist = Mathf.Sqrt(distSqr);
                Vector3 moveDir = delta / dist;
                EmitTrailParticles(last, position, moveDir, dist);
            }

            TrailPoint point = new TrailPoint
            {
                position = position,
                time = Time.time
            };
            trail.Add(point);

            if (trail.Count > maxTrailPoints)
                trail.RemoveRange(0, trail.Count - maxTrailPoints);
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
        public void PlayImpact(
            Vector3 position,
            Vector2 normal,
            Color color,
            BallImpactKind kind)
        {
            PlayImpactInternal(position, normal, color, kind, ballRadius, 1f);
        }

        /// <summary>发射瞬间炮口闪光与前向火花。</summary>
        public void PlayMuzzleFlash(Vector3 position, Vector2 forwardDir, Color color, float radius)
        {
            PlayImpactInternal(position, forwardDir, color, BallImpactKind.Muzzle, Mathf.Max(0.05f, radius), 1.05f);
        }

        /// <summary>单球消除爆裂火花、气泡珠与星芒。</summary>
        public void PlayPopBurst(Vector3 position, Color color, float radius)
        {
            PlayImpactInternal(position, Vector2.up, color, BallImpactKind.Pop, Mathf.Max(0.05f, radius), 1.42f);
        }

        /// <summary>
        /// 同色消除瞬间在整簇球之间拉出璀璨能量连线光弧，并按距中心距离做波浪延迟，
        /// 让一整片同色消除看起来有强烈的连锁引爆感。
        /// </summary>
        public void PlayMatchChainArc(
            Vector3 fromWorld,
            Vector3 toWorld,
            Color color,
            float width = 0.22f,
            float delay = 0f,
            float duration = 0.30f)
        {
            if ((toWorld - fromWorld).sqrMagnitude < 0.01f)
                return;

            if (chainArcs.Count >= MaxChainArcs)
                chainArcs.RemoveAt(0);

            Vector3 zVec = new Vector3(0f, 0f, impactDepthOffset);
            Color rich = SaturateAndLift(color, 1.18f, 0.10f);
            rich.a = 1f;

            chainArcs.Add(new ChainArc
            {
                from = fromWorld + zVec,
                to = toWorld + zVec,
                color = rich,
                startTime = Time.time + Mathf.Max(0f, delay),
                duration = Mathf.Max(0.08f, duration),
                width = Mathf.Max(0.06f, width),
                jitterSeed = NextRange(0f, 100f),
                arcBend = NextRange(-0.26f, 0.26f)
            });
        }

        /// <summary>消除中心大冲击波与庆典星尘。</summary>
        public void PlayShockwave(Vector3 position, Color color, float radius, float scaleMultiplier = 1f)
        {
            PlayImpactInternal(
                position,
                Vector2.up,
                color,
                BallImpactKind.Shockwave,
                Mathf.Max(0.05f, radius),
                Mathf.Clamp(scaleMultiplier, 1f, 3.4f)
            );
        }

        /// <summary>播放磁吸落位收缩光环与引导流光。</summary>
        public void PlaySnapEffect(Vector3 slotPos, Vector3 fromPos, Color color, float radius)
        {
            PlayImpactInternal(slotPos, Vector2.up, color, BallImpactKind.Snap, Mathf.Max(0.05f, radius), 1.08f, fromPos);
        }

        /// <summary>设置或更新主发射球上的道具强化特效光环。</summary>
        public void SetLauncherPropAura(PropType propType, Vector3 worldPos, float radius, Color ballColor)
        {
            launcherAuraProp = propType;
            launcherAuraPos = worldPos;
            launcherAuraRadius = Mathf.Max(0.08f, radius);
            launcherAuraColor = ballColor;
        }

        /// <summary>清除主发射球上的道具强化光环（取消选择或发射后调用）。</summary>
        public void ClearLauncherPropAura()
        {
            launcherAuraProp = PropType.None;
        }

        /// <summary>重开关卡等场合，一次性清掉所有残留特效。</summary>
        public void ClearAll()
        {
            trail.Clear();
            smoothTrail.Clear();
            impacts.Clear();
            particles.Clear();
            chainArcs.Clear();
            trailActive = false;
            trailEndTime = Time.time;
            trailEmitDistAccum = 0f;
            launcherAuraProp = PropType.None;
        }

        // --------------------------------------------------------------
        // 特效与粒子发射
        // --------------------------------------------------------------

        private void EmitTrailParticles(Vector3 fromPos, Vector3 toPos, Vector3 moveDir, float dist)
        {
            float spacing = Mathf.Max(0.08f, trailParticleSpacing);
            trailEmitDistAccum += dist;

            Vector3 perp = new Vector3(-moveDir.y, moveDir.x, 0f);
            if (perp.sqrMagnitude < 0.0001f)
                perp = Vector3.right;
            else
                perp.Normalize();

            int spawned = 0;
            while (trailEmitDistAccum >= spacing && spawned < 4)
            {
                trailEmitDistAccum -= spacing;
                spawned++;

                float lerpT = NextRange(0.15f, 0.95f);
                Vector3 basePos = Vector3.Lerp(fromPos, toPos, lerpT);
                float sideOffset = NextRange(-1f, 1f) * ballRadius * 0.42f;
                Vector3 spawnPos = basePos + perp * sideOffset + new Vector3(0f, 0f, trailDepthOffset * 0.5f);

                float roll = Next01();
                AtlasTile tile;
                bool isAdditive;
                Color pColor;
                float size;
                float life;

                if (roll < 0.48f)
                {
                    // 璀璨小四角星
                    tile = AtlasTile.StarSparkle;
                    isAdditive = true;
                    pColor = Color.Lerp(trailColor, Color.white, NextRange(0.35f, 0.85f));
                    size = ballRadius * NextRange(0.28f, 0.52f);
                    life = NextRange(0.22f, 0.40f);
                }
                else if (roll < 0.78f)
                {
                    // 柔和发光星尘
                    tile = AtlasTile.SoftGlow;
                    isAdditive = true;
                    pColor = Color.Lerp(trailRawColor, Color.white, NextRange(0.15f, 0.55f));
                    size = ballRadius * NextRange(0.20f, 0.36f);
                    life = NextRange(0.18f, 0.34f);
                }
                else
                {
                    // 晶莹微气泡珠（Alpha 通道在亮木板上也很清晰）
                    tile = AtlasTile.BubbleDrop;
                    isAdditive = false;
                    pColor = Brighten(trailRawColor, 0.22f);
                    size = ballRadius * NextRange(0.24f, 0.40f);
                    life = NextRange(0.26f, 0.44f);
                }

                Vector3 vel =
                    -moveDir * NextRange(0.4f, 1.5f) +
                    perp * (Mathf.Sign(sideOffset == 0f ? 1f : sideOffset) * NextRange(0.45f, 1.45f));

                SpawnParticle(new BurstParticle
                {
                    position = spawnPos,
                    velocity = vel,
                    color = pColor,
                    size = size,
                    endSizeScale = 0.15f,
                    rotation = NextRange(0f, Mathf.PI * 2f),
                    angularSpeed = NextRange(-6f, 6f),
                    age = 0f,
                    lifetime = life,
                    drag = 3.2f,
                    gravity = isAdditive ? 0.3f : 1.1f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = 0f,
                    tile = tile,
                    additive = isAdditive
                });
            }
        }

        private void PlayImpactInternal(
            Vector3 position,
            Vector2 normal,
            Color color,
            BallImpactKind kind,
            float baseRadius,
            float radiusMultiplier,
            Vector3 secondaryPos = default)
        {
            if (impacts.Count >= MaxImpacts)
                impacts.RemoveAt(0);

            Color richColor = SaturateAndLift(color, 1.15f, 0.08f);
            richColor.a = 1f;

            Vector2 safeNormal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector2.up;

            // 碰撞与消除略微朝相机前移，避免被 3D 球体前半球遮挡裁剪
            float zBias = (kind == BallImpactKind.Wall || kind == BallImpactKind.Muzzle)
                ? impactDepthOffset * 0.65f
                : impactDepthOffset;

            Vector3 visualPos = position + new Vector3(0f, 0f, zBias);
            Vector3 visualSecondary = secondaryPos != default
                ? secondaryPos + new Vector3(0f, 0f, zBias)
                : visualPos;

            Impact imp = new Impact
            {
                kind = kind,
                position = visualPos,
                secondaryPosition = visualSecondary,
                normal = safeNormal,
                startTime = Time.time,
                radius = baseRadius,
                radiusMultiplier = radiusMultiplier,
                directional = kind == BallImpactKind.Wall || kind == BallImpactKind.Bonus || kind == BallImpactKind.Muzzle,
                contracting = kind == BallImpactKind.Snap,
                spreadAngle = kind == BallImpactKind.Muzzle ? 0.58f : 1.12f,
                rotationSeed = NextRange(0f, Mathf.PI * 2f)
            };

            switch (kind)
            {
                case BallImpactKind.Wall:
                    imp.duration = impactDuration * 0.70f;
                    imp.sparks = Mathf.Max(6, sparkCount);
                    imp.color = richColor;
                    SpawnWallParticles(visualPos, safeNormal, richColor, baseRadius);
                    break;

                case BallImpactKind.Bonus:
                    imp.duration = impactDuration * 1.18f;
                    imp.sparks = sparkCount + 6;
                    imp.color = bonusColor;
                    SpawnBonusParticles(visualPos, safeNormal, bonusColor, baseRadius);
                    break;

                case BallImpactKind.Muzzle:
                    imp.duration = impactDuration * 0.58f;
                    imp.sparks = Mathf.Max(6, sparkCount);
                    imp.color = Brighten(richColor, 0.25f);
                    SpawnMuzzleParticles(visualPos, safeNormal, richColor, baseRadius);
                    break;

                case BallImpactKind.Pop:
                    imp.duration = impactDuration * 1.25f;
                    imp.sparks = Mathf.Max(10, sparkCount + 2);
                    imp.color = richColor;
                    SpawnPopParticles(visualPos, richColor, baseRadius);
                    break;

                case BallImpactKind.Shockwave:
                    imp.duration = impactDuration * 1.65f;
                    imp.sparks = Mathf.Min(24, sparkCount + 12);
                    imp.color = richColor;
                    SpawnShockwaveParticles(visualPos, richColor, baseRadius, radiusMultiplier);
                    break;

                case BallImpactKind.Snap:
                    imp.duration = impactDuration * 0.82f;
                    imp.sparks = Mathf.Max(6, sparkCount);
                    imp.color = Brighten(richColor, 0.18f);
                    SpawnSnapParticles(visualPos, richColor, baseRadius);
                    break;

                default:
                    imp.duration = impactDuration * 0.88f;
                    imp.sparks = sparkCount + 2;
                    imp.color = richColor;
                    SpawnLandParticles(visualPos, richColor, baseRadius);
                    break;
            }

            impacts.Add(imp);
        }

        private void SpawnMuzzleParticles(Vector3 pos, Vector2 dir, Color color, float radius)
        {
            float baseAngle = Mathf.Atan2(dir.y, dir.x);
            int count = 14;

            for (int i = 0; i < count; i++)
            {
                // 前 4 颗集中沿着正前方高速喷出，其余呈扇形散开
                float spread = i < 4 ? 0.22f : 0.62f;
                float angle = baseAngle + NextRange(-spread, spread);
                float spd = radius * (i < 4 ? NextRange(18f, 28f) : NextRange(10f, 21f));
                bool isStar = (i % 4) == 0;
                bool isStreak = !isStar && (i % 2) == 1;

                SpawnParticle(new BurstParticle
                {
                    position = pos + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (radius * 0.22f),
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd, 0f),
                    color = Color.Lerp(color, Color.white, isStar ? 0.72f : (isStreak ? 0.60f : 0.32f)),
                    size = radius * (isStar ? NextRange(0.42f, 0.66f) : NextRange(0.20f, 0.34f)),
                    endSizeScale = 0.08f,
                    rotation = angle,
                    angularSpeed = isStar ? NextRange(-10f, 10f) : 0f,
                    age = 0f,
                    lifetime = NextRange(0.16f, 0.30f),
                    drag = isStreak ? 4.8f : 5.6f,
                    gravity = 0.45f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = isStreak ? 0.68f : (isStar ? 0f : 0.32f),
                    tile = isStar ? AtlasTile.StarSparkle : AtlasTile.SoftGlow,
                    additive = true
                });
            }
        }

        private void SpawnWallParticles(Vector3 pos, Vector2 normal, Color color, float radius)
        {
            float baseAngle = Mathf.Atan2(normal.y, normal.x);
            int count = 10;

            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + NextRange(-1.15f, 1.15f);
                float spd = radius * NextRange(8f, 18f);
                bool isStar = (i % 3) == 0;
                bool isBubble = (i % 4) == 1;

                SpawnParticle(new BurstParticle
                {
                    position = pos,
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd, 0f),
                    color = isBubble ? color : Color.Lerp(color, Color.white, isStar ? 0.6f : 0.45f),
                    size = radius * (isStar ? NextRange(0.35f, 0.54f) : NextRange(0.20f, 0.34f)),
                    endSizeScale = 0.12f,
                    rotation = angle,
                    angularSpeed = isStar ? NextRange(-10f, 10f) : 0f,
                    age = 0f,
                    lifetime = NextRange(0.22f, 0.38f),
                    drag = 4.6f,
                    gravity = 2.4f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = (!isStar && !isBubble) ? 0.42f : 0f,
                    tile = isBubble ? AtlasTile.BubbleDrop : (isStar ? AtlasTile.StarSparkle : AtlasTile.SoftGlow),
                    additive = !isBubble
                });
            }
        }

        private void SpawnBonusParticles(Vector3 pos, Vector2 normal, Color gold, float radius)
        {
            float baseAngle = Mathf.Atan2(normal.y, normal.x);
            int count = 16;

            for (int i = 0; i < count; i++)
            {
                float angle = i < 10
                    ? baseAngle + NextRange(-1.25f, 1.25f)
                    : (float)i / count * Mathf.PI * 2f + NextRange(-0.2f, 0.2f);
                float spd = radius * NextRange(9f, 22f);
                bool isStar = (i % 2) == 0;

                SpawnParticle(new BurstParticle
                {
                    position = pos,
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd, 0f),
                    color = Color.Lerp(gold, Color.white, isStar ? NextRange(0.25f, 0.7f) : 0.4f),
                    size = radius * (isStar ? NextRange(0.44f, 0.78f) : NextRange(0.22f, 0.38f)),
                    endSizeScale = 0.12f,
                    rotation = NextRange(0f, Mathf.PI * 2f),
                    angularSpeed = isStar ? NextRange(-11f, 11f) : 0f,
                    age = 0f,
                    lifetime = NextRange(0.30f, 0.52f),
                    drag = 3.8f,
                    gravity = 2.0f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = isStar ? 0f : 0.45f,
                    tile = isStar ? AtlasTile.StarSparkle : AtlasTile.SoftGlow,
                    additive = true
                });
            }
        }

        private void SpawnLandParticles(Vector3 pos, Color color, float radius)
        {
            int count = 8;
            for (int i = 0; i < count; i++)
            {
                float angle = (float)i / count * Mathf.PI * 2f + NextRange(-0.22f, 0.22f);
                float spd = radius * NextRange(6f, 12f);
                bool isBubble = (i % 2) == 0;

                SpawnParticle(new BurstParticle
                {
                    position = pos + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (radius * 0.35f),
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd, 0f),
                    color = isBubble ? Brighten(color, 0.12f) : Color.Lerp(color, Color.white, 0.55f),
                    size = radius * NextRange(0.26f, 0.42f),
                    endSizeScale = 0.15f,
                    rotation = NextRange(0f, Mathf.PI * 2f),
                    angularSpeed = NextRange(-6f, 6f),
                    age = 0f,
                    lifetime = NextRange(0.22f, 0.36f),
                    drag = 4.4f,
                    gravity = isBubble ? 2.2f : 0.8f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = 0f,
                    tile = isBubble ? AtlasTile.BubbleDrop : AtlasTile.StarSparkle,
                    additive = !isBubble
                });
            }
        }

        private void SpawnSnapParticles(Vector3 pos, Color color, float radius)
        {
            int count = 8;
            for (int i = 0; i < count; i++)
            {
                float angle = (float)i / count * Mathf.PI * 2f + NextRange(-0.18f, 0.18f);
                float spd = radius * NextRange(5.5f, 10.5f);
                bool isStar = (i % 2) == 0;

                SpawnParticle(new BurstParticle
                {
                    position = pos + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (radius * 0.55f),
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd, 0f),
                    color = isStar ? Color.Lerp(color, Color.white, 0.65f) : Brighten(color, 0.15f),
                    size = radius * (isStar ? NextRange(0.34f, 0.54f) : NextRange(0.24f, 0.38f)),
                    endSizeScale = 0.1f,
                    rotation = NextRange(0f, Mathf.PI * 2f),
                    angularSpeed = NextRange(-8f, 8f),
                    age = 0f,
                    lifetime = NextRange(0.24f, 0.38f),
                    drag = 4.8f,
                    gravity = 1.4f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = 0f,
                    tile = isStar ? AtlasTile.StarSparkle : AtlasTile.BubbleDrop,
                    additive = isStar
                });
            }
        }

        private void SpawnPopParticles(Vector3 pos, Color color, float radius)
        {
            // 1. 晶莹彩色气泡水珠（大小错落，带轻盈上扬弧线与重力下落）
            const int bubbleCount = 8;
            for (int i = 0; i < bubbleCount; i++)
            {
                float angle = (float)i / bubbleCount * Mathf.PI * 2f + NextRange(-0.28f, 0.28f);
                float spd = radius * NextRange(8.5f, 19.5f);
                bool bigDrop = (i % 3) == 0;

                SpawnParticle(new BurstParticle
                {
                    position = pos + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (radius * 0.28f),
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd + radius * 3.0f, 0f),
                    color = Color.Lerp(color, Color.white, NextRange(0.05f, 0.30f)),
                    size = radius * (bigDrop ? NextRange(0.62f, 0.92f) : NextRange(0.32f, 0.56f)),
                    endSizeScale = 0.16f,
                    rotation = NextRange(-0.4f, 0.4f),
                    angularSpeed = NextRange(-3.5f, 3.5f),
                    age = 0f,
                    lifetime = NextRange(0.36f, 0.62f),
                    drag = 2.9f,
                    gravity = 6.8f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = 0f,
                    tile = AtlasTile.BubbleDrop,
                    additive = false
                });
            }

            // 2. 旋转闪烁四角星芒（交替球色高光、纯白星闪与暖金星辉）
            const int starCount = 8;
            for (int i = 0; i < starCount; i++)
            {
                float angle = (float)i / starCount * Mathf.PI * 2f + NextRange(-0.25f, 0.25f);
                float spd = radius * NextRange(9.5f, 22f);
                Color starCol = (i % 3 == 0)
                    ? Color.Lerp(bonusColor, Color.white, 0.38f)
                    : Color.Lerp(color, Color.white, (i % 3 == 1) ? 0.68f : 0.35f);

                SpawnParticle(new BurstParticle
                {
                    position = pos,
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd + radius * 1.4f, 0f),
                    color = starCol,
                    size = radius * NextRange(0.58f, 1.08f),
                    endSizeScale = 0.08f,
                    rotation = NextRange(0f, Mathf.PI * 2f),
                    angularSpeed = NextRange(-13f, 13f),
                    age = 0f,
                    lifetime = NextRange(0.38f, 0.68f),
                    drag = 3.5f,
                    gravity = 1.8f,
                    twinklePhase = NextRange(0f, Mathf.PI * 2f),
                    stretch = 0f,
                    tile = AtlasTile.StarSparkle,
                    additive = true
                });
            }

            // 3. 高速放射光丝（瞬间炸裂的速度拉伸火星）
            const int streakCount = 5;
            for (int i = 0; i < streakCount; i++)
            {
                float angle = (float)i / streakCount * Mathf.PI * 2f + NextRange(-0.35f, 0.35f);
                float spd = radius * NextRange(16f, 26f);

                SpawnParticle(new BurstParticle
                {
                    position = pos,
                    velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd, 0f),
                    color = Color.Lerp(color, Color.white, 0.72f),
                    size = radius * NextRange(0.24f, 0.38f),
                    endSizeScale = 0.06f,
                    rotation = angle,
                    angularSpeed = 0f,
                    age = 0f,
                    lifetime = NextRange(0.20f, 0.34f),
                    drag = 4.8f,
                    gravity = 0.6f,
                    twinklePhase = 0f,
                    stretch = 0.62f,
                    tile = AtlasTile.SoftGlow,
                    additive = true
                });
            }
        }

        private void SpawnShockwaveParticles(Vector3 pos, Color color, float radius, float scaleMultiplier)
        {
            float scale = Mathf.Clamp(scaleMultiplier, 1f, 3.2f);
            int total = Mathf.RoundToInt(Mathf.Lerp(24f, 42f, (scale - 1f) * 0.48f));

            for (int i = 0; i < total; i++)
            {
                float angle = (float)i / total * Mathf.PI * 2f + NextRange(-0.16f, 0.16f);
                float spd = radius * scale * NextRange(9.5f, 22.5f);

                int mode = i % 3;
                if (mode == 0)
                {
                    // 璀璨庆典大星芒（球色与暖金色交错闪烁，留存更久）
                    Color starCol = (i % 6 == 0)
                        ? Color.Lerp(bonusColor, Color.white, 0.30f)
                        : Color.Lerp(color, Color.white, 0.56f);

                    SpawnParticle(new BurstParticle
                    {
                        position = pos,
                        velocity = new Vector3(Mathf.Cos(angle) * spd, Mathf.Sin(angle) * spd + radius * 2.4f, 0f),
                        color = starCol,
                        size = radius * NextRange(0.75f, 1.38f) * Mathf.Lerp(1f, 1.42f, (scale - 1f) * 0.45f),
                        endSizeScale = 0.08f,
                        rotation = NextRange(0f, Mathf.PI * 2f),
                        angularSpeed = NextRange(-11f, 11f),
                        age = 0f,
                        lifetime = NextRange(0.48f, 0.84f),
                        drag = 2.8f,
                        gravity = 2.6f,
                        twinklePhase = NextRange(0f, Mathf.PI * 2f),
                        stretch = 0f,
                        tile = AtlasTile.StarSparkle,
                        additive = true
                    });
                }
                else if (mode == 1)
                {
                    // 晶莹喷泉气泡珠
                    SpawnParticle(new BurstParticle
                    {
                        position = pos + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * (radius * 0.45f),
                        velocity = new Vector3(Mathf.Cos(angle) * spd * 0.88f, Mathf.Sin(angle) * spd * 0.88f + radius * 4.2f, 0f),
                        color = Color.Lerp(color, Color.white, NextRange(0.05f, 0.28f)),
                        size = radius * NextRange(0.52f, 0.96f),
                        endSizeScale = 0.18f,
                        rotation = NextRange(-0.5f, 0.5f),
                        angularSpeed = NextRange(-4.5f, 4.5f),
                        age = 0f,
                        lifetime = NextRange(0.46f, 0.78f),
                        drag = 2.4f,
                        gravity = 8.0f,
                        twinklePhase = NextRange(0f, Mathf.PI * 2f),
                        stretch = 0f,
                        tile = AtlasTile.BubbleDrop,
                        additive = false
                    });
                }
                else
                {
                    // 长尾高速放射光针
                    SpawnParticle(new BurstParticle
                    {
                        position = pos,
                        velocity = new Vector3(Mathf.Cos(angle) * spd * 1.28f, Mathf.Sin(angle) * spd * 1.28f, 0f),
                        color = Color.Lerp(color, Color.white, 0.75f),
                        size = radius * NextRange(0.28f, 0.48f),
                        endSizeScale = 0.06f,
                        rotation = angle,
                        angularSpeed = 0f,
                        age = 0f,
                        lifetime = NextRange(0.26f, 0.44f),
                        drag = 4.2f,
                        gravity = 0.8f,
                        twinklePhase = 0f,
                        stretch = 0.65f,
                        tile = AtlasTile.SoftGlow,
                        additive = true
                    });
                }
            }
        }

        private void SpawnParticle(BurstParticle p)
        {
            if (particles.Count >= MaxParticles)
                particles.RemoveAt(0);

            particles.Add(p);
        }

        // --------------------------------------------------------------
        // 每帧更新与重建双通道 Mesh
        // --------------------------------------------------------------

        private void Update()
        {
            float now = Time.time;
            float dt = Time.deltaTime;

            PruneTrail(now);
            PruneImpacts(now);
            PruneChainArcs(now);
            UpdateParticles(dt);

            alphaPass.ClearBuffers();
            additivePass.ClearBuffers();

            DrawTrail(now);
            DrawChainArcs(now);
            DrawImpacts(now);
            DrawParticles(now);
            DrawLauncherPropAura(now);

            alphaPass.Flush();
            additivePass.Flush();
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

        private void PruneChainArcs(float now)
        {
            for (int i = chainArcs.Count - 1; i >= 0; i--)
            {
                if (now - chainArcs[i].startTime >= chainArcs[i].duration)
                    chainArcs.RemoveAt(i);
            }
        }

        /// <summary>绘制同色消除球簇之间的能量连锁光弧（微弯电流折线 + 双层柔光 + 节点星闪）。</summary>
        private void DrawChainArcs(float now)
        {
            if (chainArcs.Count == 0)
                return;

            GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            const int segs = 5;

            for (int a = 0; a < chainArcs.Count; a++)
            {
                ChainArc arc = chainArcs[a];
                if (now < arc.startTime)
                    continue;

                float t = Mathf.Clamp01((now - arc.startTime) / arc.duration);
                // 前 22% 沿线急速蔓延，随后整体高亮闪烁消散
                float headT = Mathf.Clamp01(t / 0.22f);
                float fade = Mathf.Pow(1f - t, 1.35f);
                if (fade <= 0.005f)
                    continue;

                Vector3 delta = arc.to - arc.from;
                float dist = delta.magnitude;
                if (dist < 0.001f)
                    continue;

                Vector3 dir = delta / dist;
                Vector3 perp = new Vector3(-dir.y, dir.x, 0f);

                float outerHalfW = arc.width * 1.45f * (0.45f + 0.55f * fade) * 0.5f;
                float innerHalfW = arc.width * 0.68f * (0.45f + 0.55f * fade) * 0.5f;

                Color outerCol = arc.color;
                outerCol.a = 0.65f * fade;

                Color coreCol = Color.Lerp(arc.color, Color.white, 0.78f);
                coreCol.a = 0.96f * fade;

                Vector3 prevPt = arc.from;
                for (int s = 1; s <= segs; s++)
                {
                    float frac = (float)s / segs;
                    if (frac > headT + 0.2f)
                        break;

                    float clampedFrac = Mathf.Min(frac, headT);
                    float env = Mathf.Sin(clampedFrac * Mathf.PI);
                    float wobble = Mathf.Sin(clampedFrac * 10f + arc.jitterSeed + now * 28f) * 0.14f;
                    Vector3 curPt = Vector3.Lerp(arc.from, arc.to, clampedFrac) +
                                    perp * ((arc.arcBend + wobble) * dist * env);

                    // 外层饱满彩晕（Alpha）
                    AddTexturedQuad(
                        alphaPass,
                        prevPt + perp * outerHalfW,
                        prevPt - perp * outerHalfW,
                        curPt - perp * outerHalfW,
                        curPt + perp * outerHalfW,
                        new Vector2(uMid, v1),
                        new Vector2(uMid, v0),
                        new Vector2(uMid, v0),
                        new Vector2(uMid, v1),
                        outerCol, outerCol, outerCol, outerCol
                    );

                    // 内层高能电光芯（Additive）
                    AddTexturedQuad(
                        additivePass,
                        prevPt + perp * innerHalfW,
                        prevPt - perp * innerHalfW,
                        curPt - perp * innerHalfW,
                        curPt + perp * innerHalfW,
                        new Vector2(uMid, v1),
                        new Vector2(uMid, v0),
                        new Vector2(uMid, v0),
                        new Vector2(uMid, v1),
                        coreCol, coreCol, coreCol, coreCol
                    );

                    prevPt = curPt;
                }

                // 端点能量星闪
                if (t < 0.65f)
                {
                    float nodeFade = 1f - t / 0.65f;
                    Color nodeCol = Color.Lerp(arc.color, Color.white, 0.82f);
                    nodeCol.a = nodeFade * 0.85f;
                    AddSprite(additivePass, prevPt, arc.width * 3.8f * nodeFade, now * 7f + arc.jitterSeed, nodeCol, AtlasTile.StarSparkle);
                }
            }
        }

        private void UpdateParticles(float dt)
        {
            if (dt <= 0f)
                return;

            for (int i = particles.Count - 1; i >= 0; i--)
            {
                BurstParticle p = particles[i];
                p.age += dt;

                if (p.age >= p.lifetime)
                {
                    int last = particles.Count - 1;
                    if (i != last)
                        particles[i] = particles[last];
                    particles.RemoveAt(last);
                    continue;
                }

                float damping = Mathf.Exp(-p.drag * dt);
                p.velocity *= damping;
                p.velocity.y -= p.gravity * dt;
                p.position += p.velocity * dt;
                p.rotation += p.angularSpeed * dt;

                particles[i] = p;
            }
        }

        // --------------------------------------------------------------
        // 1. 彗星拖尾绘制（三层柔化光带 + 双螺旋能量丝 + 彗头辉光）
        // --------------------------------------------------------------

        private void DrawTrail(float now)
        {
            int rawCount = trail.Count;
            if (rawCount < 2)
                return;

            float fade = 1f;
            if (!trailActive)
            {
                fade = Mathf.Clamp01(
                    1f - (now - trailEndTime) / Mathf.Max(0.01f, trailFadeDuration));
                fade = fade * fade;
            }

            if (fade <= 0.001f)
                return;

            BuildSmoothTrail();
            int count = smoothTrail.Count;
            if (count < 2)
                return;

            float launchBoost = 0f;
            if (trailActive && launchTrailBoostDuration > 0.001f)
            {
                float elapsed = now - trailStartTime;
                if (elapsed < launchTrailBoostDuration)
                {
                    float u = 1f - Mathf.Clamp01(elapsed / launchTrailBoostDuration);
                    launchBoost = u * u;
                }
            }

            float baseWidth = ballRadius * trailWidthScale * (1f + launchBoost * launchTrailWidthBoost);
            float alphaBoost = 1f + launchBoost * 0.25f;

            // 层 1 (Alpha 主体层)：饱满彩晕光带，确保在浅色木板上清晰醒目
            Color outerBodyCol = trailRawColor;
            DrawFeatheredRibbon(
                alphaPass,
                count,
                baseWidth * 1.65f,
                outerBodyCol,
                trailAlpha * 0.52f * fade,
                widthPower: 0.85f,
                alphaPower: 1.35f,
                pulseStrength: 0.06f,
                now: now
            );

            // 层 2 (Additive 辉光层)：中层高能流光带 + 脉动流光波纹
            Color midGlowCol = trailColor;
            DrawFeatheredRibbon(
                additivePass,
                count,
                baseWidth * 1.25f,
                midGlowCol,
                Mathf.Min(1f, trailAlpha * 0.78f * fade * alphaBoost),
                widthPower: 0.95f,
                alphaPower: 1.20f,
                pulseStrength: 0.16f,
                now: now
            );

            // 层 3 (Additive 核心层)：白热彗星内芯
            Color coreCol = Color.Lerp(trailColor, Color.white, 0.78f);
            DrawFeatheredRibbon(
                additivePass,
                count,
                baseWidth * 0.48f,
                coreCol,
                Mathf.Min(1f, trailAlpha * 0.95f * fade * alphaBoost),
                widthPower: 1.25f,
                alphaPower: 1.50f,
                pulseStrength: 0.08f,
                now: now
            );

            // 层 4 (Additive 双螺旋丝带)：环绕主拖尾的灵动魔法光丝
            Color wispCol = Color.Lerp(trailColor, Color.white, 0.55f);
            DrawHelicalWisp(additivePass, count, baseWidth * 0.18f, baseWidth * 0.46f, wispCol, trailAlpha * 0.62f * fade, 0f, now);
            DrawHelicalWisp(additivePass, count, baseWidth * 0.15f, baseWidth * 0.38f, Color.Lerp(bonusColor, trailColor, 0.65f), trailAlpha * 0.48f * fade, Mathf.PI, now);

            // 彗星头部包裹辉光（飞行中随球前进）
            if (trailActive)
            {
                Vector3 headPos = smoothTrail[count - 1].position;
                float pulse = 0.92f + 0.10f * Mathf.Sin(now * 28f);

                Color haloAlpha = trailRawColor;
                haloAlpha.a = 0.34f * fade;
                AddSprite(alphaPass, headPos, ballRadius * 2.25f * pulse, 0f, haloAlpha, AtlasTile.SoftGlow);

                Color haloAdd = Color.Lerp(trailColor, Color.white, 0.45f);
                haloAdd.a = 0.68f * fade;
                AddSprite(additivePass, headPos, ballRadius * 2.05f * pulse, 0f, haloAdd, AtlasTile.SoftGlow);

                // 球面正前方的微弱星芒反光
                Vector3 glintPos = trail[rawCount - 1].position + new Vector3(0f, 0f, impactDepthOffset);
                Color glintCol = Color.Lerp(trailColor, Color.white, 0.75f);
                glintCol.a = 0.55f * fade;
                AddSprite(additivePass, glintPos, ballRadius * 1.15f * pulse, now * 5.5f, glintCol, AtlasTile.StarSparkle);
            }
        }

        private void BuildSmoothTrail()
        {
            smoothTrail.Clear();
            int rawCount = trail.Count;
            if (rawCount < 2)
                return;

            Vector3 depthVec = new Vector3(0f, 0f, trailDepthOffset);
            float accumDist = 0f;

            Vector3 pFirst = trail[0].position + depthVec;
            smoothTrail.Add(new SmoothPoint { position = pFirst, arcDist = 0f });

            for (int i = 0; i < rawCount - 1 && smoothTrail.Count < MaxSubdividedTrail - 2; i++)
            {
                Vector3 p0 = trail[Mathf.Max(0, i - 1)].position + depthVec;
                Vector3 p1 = trail[i].position + depthVec;
                Vector3 p2 = trail[i + 1].position + depthVec;
                Vector3 p3 = trail[Mathf.Min(rawCount - 1, i + 2)].position + depthVec;

                Vector3 seg = p2 - p1;
                float segLen = seg.magnitude;
                if (segLen < 0.0001f)
                    continue;

                // 撞墙/撞奖励球的急转折角保持锐利，其余平滑段做 Catmull-Rom 细分
                bool isSharpCorner = false;
                if (i > 0)
                {
                    Vector3 prevSeg = p1 - p0;
                    if (prevSeg.sqrMagnitude > 0.0001f &&
                        Vector3.Dot(prevSeg.normalized, seg / segLen) < 0.65f)
                    {
                        isSharpCorner = true;
                    }
                }

                if (!isSharpCorner && i < rawCount - 2)
                {
                    Vector3 nextSeg = p3 - p2;
                    if (nextSeg.sqrMagnitude > 0.0001f &&
                        Vector3.Dot(seg / segLen, nextSeg.normalized) < 0.65f)
                    {
                        isSharpCorner = true;
                    }
                }

                if (!isSharpCorner && segLen > 0.14f)
                {
                    Vector3 mid = EvalCatmullRom(p0, p1, p2, p3, 0.5f);
                    accumDist += Vector3.Distance(smoothTrail[smoothTrail.Count - 1].position, mid);
                    smoothTrail.Add(new SmoothPoint { position = mid, arcDist = accumDist });
                }

                accumDist += Vector3.Distance(smoothTrail[smoothTrail.Count - 1].position, p2);
                smoothTrail.Add(new SmoothPoint { position = p2, arcDist = accumDist });
            }

            float totalDist = Mathf.Max(0.0001f, accumDist);
            for (int i = 0; i < smoothTrail.Count; i++)
            {
                SmoothPoint sp = smoothTrail[i];
                sp.t = sp.arcDist / totalDist;
                smoothTrail[i] = sp;
            }
        }

        private static Vector3 EvalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3
            );
        }

        private void DrawFeatheredRibbon(
            MeshPass pass,
            int count,
            float maxWidth,
            Color baseColor,
            float maxAlpha,
            float widthPower,
            float alphaPower,
            float pulseStrength,
            float now)
        {
            GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            for (int i = 0; i < count - 1; i++)
            {
                SmoothPoint s0 = smoothTrail[i];
                SmoothPoint s1 = smoothTrail[i + 1];

                Vector3 n0 = SmoothTrailNormal(i, count);
                Vector3 n1 = SmoothTrailNormal(i + 1, count);

                float pulse0 = 1f + pulseStrength * Mathf.Sin(s0.arcDist * 2.4f - now * 24f);
                float pulse1 = 1f + pulseStrength * Mathf.Sin(s1.arcDist * 2.4f - now * 24f);

                float w0 = maxWidth * Mathf.Pow(s0.t, widthPower) * pulse0 * 0.5f;
                float w1 = maxWidth * Mathf.Pow(s1.t, widthPower) * pulse1 * 0.5f;

                Color c0 = baseColor;
                c0.a = maxAlpha * Mathf.Pow(s0.t, alphaPower);

                Color c1 = baseColor;
                c1.a = maxAlpha * Mathf.Pow(s1.t, alphaPower);

                AddTexturedQuad(
                    pass,
                    s0.position + n0 * w0,
                    s0.position - n0 * w0,
                    s1.position - n1 * w1,
                    s1.position + n1 * w1,
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    c0, c0, c1, c1
                );
            }
        }

        private void DrawHelicalWisp(
            MeshPass pass,
            int count,
            float strandWidth,
            float orbitAmplitude,
            Color color,
            float maxAlpha,
            float phaseOffset,
            float now)
        {
            GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            for (int i = 0; i < count - 1; i++)
            {
                SmoothPoint s0 = smoothTrail[i];
                SmoothPoint s1 = smoothTrail[i + 1];

                Vector3 n0 = SmoothTrailNormal(i, count);
                Vector3 n1 = SmoothTrailNormal(i + 1, count);

                // 两端（尾尖与球心）振幅收拢，中段舒展波动
                float env0 = Mathf.Sin(s0.t * Mathf.PI);
                float env1 = Mathf.Sin(s1.t * Mathf.PI);

                float off0 = Mathf.Sin(s0.arcDist * 1.9f - now * 18f + phaseOffset) * orbitAmplitude * env0;
                float off1 = Mathf.Sin(s1.arcDist * 1.9f - now * 18f + phaseOffset) * orbitAmplitude * env1;

                Vector3 p0 = s0.position + n0 * off0;
                Vector3 p1 = s1.position + n1 * off1;

                float w0 = strandWidth * (0.25f + 0.75f * env0) * 0.5f;
                float w1 = strandWidth * (0.25f + 0.75f * env1) * 0.5f;

                Color c0 = color;
                c0.a = maxAlpha * env0 * s0.t;

                Color c1 = color;
                c1.a = maxAlpha * env1 * s1.t;

                AddTexturedQuad(
                    pass,
                    p0 + n0 * w0,
                    p0 - n0 * w0,
                    p1 - n1 * w1,
                    p1 + n1 * w1,
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    c0, c0, c1, c1
                );
            }
        }

        private Vector3 SmoothTrailNormal(int index, int count)
        {
            Vector3 d;
            if (index == 0)
                d = smoothTrail[1].position - smoothTrail[0].position;
            else if (index == count - 1)
                d = smoothTrail[count - 1].position - smoothTrail[count - 2].position;
            else
                d = smoothTrail[index + 1].position - smoothTrail[index - 1].position;

            d.z = 0f;
            if (d.sqrMagnitude < 0.000001f)
                d = Vector3.right;
            else
                d.Normalize();

            return new Vector3(-d.y, d.x, 0f);
        }

        // --------------------------------------------------------------
        // 2. 冲击波、星芒闪光、磁吸束与速度火花
        // --------------------------------------------------------------

        private void DrawImpacts(float now)
        {
            for (int k = 0; k < impacts.Count; k++)
            {
                Impact imp = impacts[k];

                float t = Mathf.Clamp01(
                    (now - imp.startTime) / Mathf.Max(0.01f, imp.duration));

                float easeOut = 1f - (1f - t) * (1f - t) * (1f - t);
                float fade = Mathf.Pow(1f - t, 1.4f);

                if (fade <= 0.001f)
                    continue;

                float ringRadius = imp.contracting
                    ? imp.radius * Mathf.Lerp(2.15f, 0.90f, easeOut)
                    : imp.radius * impactRadiusScale * imp.radiusMultiplier * (0.28f + 1.42f * easeOut);

                float thickness = imp.radius * impactRingThicknessScale *
                                  Mathf.Lerp(1.45f, 0.32f, easeOut);

                // 外层饱和彩晕光环（Alpha 层）
                Color alphaRingCol = imp.color;
                alphaRingCol.a = fade * (imp.kind == BallImpactKind.Shockwave ? 0.72f : 0.65f);
                AddFeatheredRing(alphaPass, imp.position, ringRadius, thickness * 1.45f, alphaRingCol, RingSegments);

                // 内层高能亮边光环（Additive 层）
                Color addRingCol = Color.Lerp(imp.color, Color.white, 0.52f);
                addRingCol.a = fade * 0.92f;
                AddFeatheredRing(additivePass, imp.position, ringRadius, thickness * 0.85f, addRingCol, RingSegments);

                // 大消除冲击波 / 奖励球反弹 / 单球消除：增加第二道错峰白金次级波
                if ((imp.kind == BallImpactKind.Shockwave ||
                     imp.kind == BallImpactKind.Bonus ||
                     imp.kind == BallImpactKind.Pop) && t > 0.12f)
                {
                    float t2 = Mathf.Clamp01((t - 0.12f) / 0.88f);
                    float ease2 = 1f - (1f - t2) * (1f - t2);
                    float fade2 = Mathf.Pow(1f - t2, 1.45f);
                    float r2 = imp.radius * impactRadiusScale * imp.radiusMultiplier * (0.20f + 1.22f * ease2);

                    Color ring2Col = Color.Lerp(imp.kind == BallImpactKind.Bonus ? bonusColor : imp.color, Color.white, 0.72f);
                    ring2Col.a = fade2 * (imp.kind == BallImpactKind.Pop ? 0.62f : 0.82f);
                    AddFeatheredRing(additivePass, imp.position, r2, thickness * 0.72f, ring2Col, RingSegments);
                }

                // 大连击冲击波追加第三道暖金色庆典外环
                if (imp.kind == BallImpactKind.Shockwave && imp.radiusMultiplier >= 1.45f && t > 0.20f)
                {
                    float t3 = Mathf.Clamp01((t - 0.20f) / 0.80f);
                    float ease3 = 1f - (1f - t3) * (1f - t3) * (1f - t3);
                    float fade3 = Mathf.Pow(1f - t3, 1.5f);
                    float r3 = imp.radius * impactRadiusScale * imp.radiusMultiplier * (0.35f + 1.55f * ease3);

                    Color goldWave = Color.Lerp(bonusColor, Color.white, 0.35f);
                    goldWave.a = fade3 * 0.72f;
                    AddFeatheredRing(additivePass, imp.position, r3, thickness * 0.88f, goldWave, RingSegments);
                }

                // 磁吸落位：羽化能量引导束
                if (imp.contracting && t < 0.62f)
                {
                    DrawSnapTether(imp, t);
                }

                // 发射出膛：额外绘制一道沿发射方向的前向推进爆焰
                if (imp.kind == BallImpactKind.Muzzle && t < 0.52f)
                {
                    float mu = t / 0.52f;
                    float mFade = (1f - mu) * (1f - mu);
                    Vector3 fwd = new Vector3(imp.normal.x, imp.normal.y, 0f);
                    if (fwd.sqrMagnitude > 0.0001f)
                    {
                        fwd.Normalize();
                        float halfLen = imp.radius * (1.15f + 1.05f * easeOut);
                        float halfWid = imp.radius * (0.68f * (1f - mu * 0.55f));
                        Vector3 flameCenter = imp.position + fwd * (halfLen * 0.68f);

                        Color outerFlame = Color.Lerp(imp.color, Color.white, 0.35f);
                        outerFlame.a = mFade * 0.78f;
                        AddOrientedSprite(additivePass, flameCenter, fwd, halfLen, halfWid, outerFlame, AtlasTile.SoftGlow);

                        Color innerFlame = Color.Lerp(imp.color, Color.white, 0.85f);
                        innerFlame.a = mFade * 0.96f;
                        AddOrientedSprite(additivePass, flameCenter - fwd * (halfLen * 0.12f), fwd, halfLen * 0.72f, halfWid * 0.52f, innerFlame, AtlasTile.SoftGlow);
                    }
                }

                // 瞬时中心柔光核 + 旋转星芒爆闪
                float flashEnd = imp.kind == BallImpactKind.Shockwave ? 0.55f : 0.42f;
                if (t < flashEnd)
                {
                    float u = t / flashEnd;
                    float flashFade = (1f - u) * (1f - u);
                    float popGrow = Mathf.Sin(Mathf.Min(1f, u * 2.2f) * Mathf.PI * 0.5f);

                    float coreSize = imp.radius * 2.1f * imp.radiusMultiplier * (0.45f + 0.75f * popGrow);

                    // 柔光核
                    Color glowCore = Color.Lerp(imp.color, Color.white, 0.65f);
                    glowCore.a = flashFade * 0.85f;
                    AddSprite(additivePass, imp.position, coreSize, 0f, glowCore, AtlasTile.SoftGlow);

                    // 旋转四角星芒（Shockwave / Bonus / Pop 画双层八芒星）
                    float starSize = coreSize * (imp.kind == BallImpactKind.Shockwave ? 1.55f : 1.25f);
                    float rot = imp.rotationSeed + u * 1.4f;

                    Color starCol = Color.Lerp(imp.color, Color.white, 0.80f);
                    starCol.a = flashFade * 0.95f;
                    AddSprite(additivePass, imp.position, starSize, rot, starCol, AtlasTile.StarSparkle);

                    if (imp.kind == BallImpactKind.Shockwave ||
                        imp.kind == BallImpactKind.Bonus ||
                        imp.kind == BallImpactKind.Pop)
                    {
                        Color secondStarCol = Color.Lerp(bonusColor, Color.white, 0.45f);
                        secondStarCol.a = flashFade * 0.82f;
                        AddSprite(additivePass, imp.position, starSize * 0.86f, rot + Mathf.PI * 0.25f, secondStarCol, AtlasTile.StarSparkle);

                        if (imp.kind == BallImpactKind.Shockwave)
                        {
                            // 大消除中心再叠第三层 12 芒星辉 + 饱和彩晕底光，爆发力更强
                            Color thirdStarCol = Color.Lerp(imp.color, Color.white, 0.65f);
                            thirdStarCol.a = flashFade * 0.68f;
                            AddSprite(additivePass, imp.position, starSize * 1.18f, -rot * 0.8f + Mathf.PI * 0.125f, thirdStarCol, AtlasTile.StarSparkle);

                            Color alphaAura = imp.color;
                            alphaAura.a = flashFade * 0.45f;
                            AddSprite(alphaPass, imp.position, coreSize * 1.35f, 0f, alphaAura, AtlasTile.SoftGlow);
                        }
                    }
                }

                // 高速放射针状星光丝
                DrawImpactNeedles(imp, easeOut, t, fade);
            }
        }

        private void DrawSnapTether(Impact imp, float t)
        {
            Vector3 delta = imp.position - imp.secondaryPosition;
            delta.z = 0f;
            if (delta.sqrMagnitude <= 0.001f)
                return;

            float tetherFade = 1f - t / 0.62f;
            Vector3 d = delta.normalized;
            Vector3 n = new Vector3(-d.y, d.x, 0f) * (imp.radius * 0.30f * tetherFade);

            GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            Color head = Color.Lerp(imp.color, Color.white, 0.65f);
            head.a = tetherFade * 0.92f;
            Color tail = imp.color;
            tail.a = tetherFade * 0.12f;

            AddTexturedQuad(
                additivePass,
                imp.secondaryPosition + n * 0.45f,
                imp.secondaryPosition - n * 0.45f,
                imp.position - n,
                imp.position + n,
                new Vector2(uMid, v1),
                new Vector2(uMid, v0),
                new Vector2(uMid, v0),
                new Vector2(uMid, v1),
                tail, tail, head, head
            );
        }

        private void DrawImpactNeedles(Impact imp, float easeOut, float t, float fade)
        {
            if (imp.sparks <= 0)
                return;

            GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            float baseAngle = imp.directional
                ? Mathf.Atan2(imp.normal.y, imp.normal.x)
                : imp.rotationSeed;

            float spread = imp.directional ? imp.spreadAngle : Mathf.PI * 2f;

            float baseTravel = imp.radius * imp.radiusMultiplier *
                               (0.26f + impactRadiusScale * 1.85f * easeOut);

            float width = Mathf.Max(0.015f, imp.radius * sparkSizeScale * 1.45f * (1f - 0.68f * t));
            float baseStreak = Mathf.Max(width * 1.8f, imp.radius * 0.85f * imp.radiusMultiplier * (1f - t) * (1f - t * 0.35f));

            Color tipColor = Color.Lerp(imp.color, Color.white, 0.72f);
            tipColor.a = fade * 0.95f;

            Color tailColor = imp.color;
            tailColor.a = 0f;

            for (int i = 0; i < imp.sparks; i++)
            {
                float u = imp.sparks > 1 ? (float)i / (imp.sparks - 1) : 0.5f;
                float angle = imp.directional
                    ? baseAngle + (u - 0.5f) * 2f * spread
                    : baseAngle + u * spread;

                float hash = Mathf.Sin(i * 12.9898f + imp.startTime * 7.77f);
                angle += hash * 0.16f;

                float speedVar = 0.75f + 0.42f * Mathf.Abs(hash);
                float travel = baseTravel * speedVar;
                float streakLen = baseStreak * speedVar;

                Vector3 dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 perp = new Vector3(-dir.y, dir.x, 0f) * (width * 0.5f);

                Vector3 tip = imp.position + dir * travel;
                Vector3 tail = imp.position + dir * Mathf.Max(0f, travel - streakLen);

                AddTexturedQuad(
                    additivePass,
                    tail + perp * 0.25f,
                    tail - perp * 0.25f,
                    tip - perp,
                    tip + perp,
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    tailColor, tailColor, tipColor, tipColor
                );
            }
        }

        // --------------------------------------------------------------
        // 3. 物理粒子绘制（飘散星尘、高光气泡珠、旋转星芒、速度拉伸光丝）
        // --------------------------------------------------------------

        private void DrawParticles(float now)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                BurstParticle p = particles[i];
                float t = Mathf.Clamp01(p.age / Mathf.Max(0.01f, p.lifetime));

                // 前 12% 快速弹入，后段平滑淡出
                float alphaIn = Mathf.Clamp01(t / 0.12f);
                float alphaOut = Mathf.Pow(1f - t, 1.35f);
                float alpha = alphaIn * alphaOut;

                if (alpha <= 0.005f)
                    continue;

                float sizeScale = Mathf.Lerp(1f, p.endSizeScale, t);

                // 四角星带高频呼吸闪烁，增强童话魔法质感
                if (p.tile == AtlasTile.StarSparkle)
                {
                    float twinkle = 0.78f + 0.30f * Mathf.Sin(now * 24f + p.twinklePhase);
                    sizeScale *= twinkle;
                }

                float curSize = p.size * sizeScale;
                if (curSize <= 0.002f)
                    continue;

                Color col = p.color;
                col.a = alpha * (p.additive ? 0.95f : 0.90f);

                MeshPass pass = p.additive ? additivePass : alphaPass;

                if (p.stretch > 0.01f && p.velocity.sqrMagnitude > 0.01f)
                {
                    Vector3 dir = p.velocity;
                    dir.z = 0f;
                    float spd = dir.magnitude;
                    if (spd > 0.001f)
                    {
                        dir /= spd;
                        float halfLen = curSize * (0.65f + Mathf.Min(3.2f, spd * p.stretch * 0.22f));
                        float halfWid = curSize * 0.42f;
                        AddOrientedSprite(pass, p.position, dir, halfLen, halfWid, col, p.tile);
                        continue;
                    }
                }

                AddSprite(pass, p.position, curSize, p.rotation, col, p.tile);
            }
        }

        // --------------------------------------------------------------
        // 4. 主发射球道具强化光环（彩虹球 / 追踪球 / 染色球）
        // --------------------------------------------------------------

        private void DrawLauncherPropAura(float now)
        {
            if (launcherAuraProp == PropType.None)
                return;

            float r = launcherAuraRadius;
            Vector3 center = launcherAuraPos + new Vector3(0f, 0f, impactDepthOffset * 0.7f);
            float pulse = 1f + 0.08f * Mathf.Sin(now * 6.5f);

            if (launcherAuraProp == PropType.Rainbow)
            {
                // 彩虹球：旋转七彩光环 + 4 颗环绕闪烁星芒
                const int segs = 24;
                GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
                float uMid = (u0 + u1) * 0.5f;
                float ringR = r * 1.38f * pulse;
                float thick = r * 0.36f;
                float inner = Mathf.Max(0f, ringR - thick * 0.5f);
                float outer = ringR + thick * 0.5f;

                for (int i = 0; i < segs; i++)
                {
                    float a0 = (float)i / segs * Mathf.PI * 2f;
                    float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                    Vector3 d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);

                    Color c0 = Color.HSVToRGB(Mathf.Repeat((float)i / segs + now * 0.65f, 1f), 0.85f, 1f);
                    Color c1 = Color.HSVToRGB(Mathf.Repeat((float)(i + 1) / segs + now * 0.65f, 1f), 0.85f, 1f);
                    Color aCol0 = new Color(c0.r, c0.g, c0.b, 0.82f);
                    Color aCol1 = new Color(c1.r, c1.g, c1.b, 0.82f);

                    AddTexturedQuad(
                        alphaPass,
                        center + d0 * inner, center + d0 * outer, center + d1 * outer, center + d1 * inner,
                        new Vector2(uMid, v0), new Vector2(uMid, v1), new Vector2(uMid, v1), new Vector2(uMid, v0),
                        aCol0, aCol0, aCol1, aCol1
                    );

                    Color addCol0 = new Color(c0.r, c0.g, c0.b, 0.55f);
                    Color addCol1 = new Color(c1.r, c1.g, c1.b, 0.55f);
                    AddTexturedQuad(
                        additivePass,
                        center + d0 * (inner * 0.96f), center + d0 * (outer * 1.06f),
                        center + d1 * (outer * 1.06f), center + d1 * (inner * 0.96f),
                        new Vector2(uMid, v0), new Vector2(uMid, v1), new Vector2(uMid, v1), new Vector2(uMid, v0),
                        addCol0, addCol0, addCol1, addCol1
                    );
                }

                for (int k = 0; k < 4; k++)
                {
                    float ang = now * 2.8f + k * (Mathf.PI * 0.5f);
                    Vector3 spPos = center + new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), -0.04f) * (ringR * 1.12f);
                    Color sc = Color.HSVToRGB(Mathf.Repeat(k * 0.25f + now * 0.7f, 1f), 0.45f, 1f);
                    sc.a = 0.95f;
                    float twinkle = 0.78f + 0.30f * Mathf.Sin(now * 14f + k * 1.7f);
                    AddSprite(additivePass, spPos, r * 0.72f * twinkle, now * 3.5f + k, sc, AtlasTile.StarSparkle);
                }
            }
            else if (launcherAuraProp == PropType.Homing)
            {
                // 追踪球：青金双层准星锁定环 + 4 方向呼吸准星刻度
                Color cyanCol = new Color(0.22f, 0.92f, 1f, 0.85f);
                Color goldCol = new Color(1f, 0.86f, 0.28f, 0.92f);

                float outerR = r * 1.48f * pulse;
                AddFeatheredRing(alphaPass, center, outerR, r * 0.22f, cyanCol, 28);
                AddFeatheredRing(additivePass, center, outerR, r * 0.32f, new Color(0.35f, 0.95f, 1f, 0.60f), 28);
                AddFeatheredRing(additivePass, center, r * 1.14f, r * 0.16f, new Color(1f, 0.92f, 0.45f, 0.65f), 24);

                float rot = now * 1.6f;
                float tickPulse = 1f + 0.14f * Mathf.Sin(now * 9f);
                for (int k = 0; k < 4; k++)
                {
                    float ang = rot + k * (Mathf.PI * 0.5f);
                    Vector3 dir = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                    Vector3 tickPos = center + dir * (outerR * 1.02f * tickPulse) + new Vector3(0f, 0f, -0.04f);
                    AddOrientedSprite(additivePass, tickPos, dir, r * 0.42f, r * 0.14f, goldCol, AtlasTile.SoftGlow);
                    AddSprite(additivePass, tickPos + dir * (r * 0.14f), r * 0.46f, ang, Color.white, AtlasTile.StarSparkle);
                }
            }
            else if (launcherAuraProp == PropType.Dye)
            {
                // 染色球：跟随主球色的绚丽颜料光环 + 5 颗环绕颜料水珠
                Color vivid = SaturateAndLift(launcherAuraColor, 1.22f, 0.10f);
                Color ringAlpha = new Color(vivid.r, vivid.g, vivid.b, 0.84f);
                Color ringAdd = Color.Lerp(vivid, Color.white, 0.45f);
                ringAdd.a = 0.58f;

                float ringR = r * 1.34f * pulse;
                AddFeatheredRing(alphaPass, center, ringR, r * 0.30f, ringAlpha, 26);
                AddFeatheredRing(additivePass, center, ringR * 1.04f, r * 0.36f, ringAdd, 26);

                const int dropCount = 5;
                for (int k = 0; k < dropCount; k++)
                {
                    float ang = now * 2.4f + k * (Mathf.PI * 2f / dropCount);
                    float bob = 1f + 0.12f * Mathf.Sin(now * 7f + k * 1.3f);
                    Vector3 dropPos = center + new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), -0.04f) * (ringR * 1.12f * bob);
                    float dropSize = r * (0.48f + 0.12f * Mathf.Sin(now * 6f + k));

                    Color dropCol = new Color(vivid.r, vivid.g, vivid.b, 0.94f);
                    AddSprite(alphaPass, dropPos, dropSize, ang, dropCol, AtlasTile.BubbleDrop);

                    Color shineCol = Color.Lerp(vivid, Color.white, 0.65f);
                    shineCol.a = 0.68f;
                    AddSprite(additivePass, dropPos, dropSize * 0.72f, -now * 3f + k, shineCol, AtlasTile.SoftGlow);
                }
            }
        }

        // --------------------------------------------------------------
        // 几何写入辅助（UV 贴图四边形 / 柔化圆环 / 旋转精灵）
        // --------------------------------------------------------------

        private static void AddFeatheredRing(
            MeshPass pass,
            Vector3 center,
            float radius,
            float thickness,
            Color color,
            int segments)
        {
            if (radius <= 0f || thickness <= 0f || color.a <= 0.001f)
                return;

            GetTileUV(AtlasTile.SoftRibbon, out float u0, out float v0, out float u1, out float v1);
            float uMid = (u0 + u1) * 0.5f;

            float inner = Mathf.Max(0f, radius - thickness * 0.5f);
            float outer = radius + thickness * 0.5f;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)i / segments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;

                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                Vector3 d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);

                AddTexturedQuad(
                    pass,
                    center + d0 * inner,
                    center + d0 * outer,
                    center + d1 * outer,
                    center + d1 * inner,
                    new Vector2(uMid, v0),
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v1),
                    new Vector2(uMid, v0),
                    color, color, color, color
                );
            }
        }

        private static void AddSprite(
            MeshPass pass,
            Vector3 center,
            float size,
            float rotationRad,
            Color color,
            AtlasTile tile)
        {
            if (size <= 0f || color.a <= 0.001f)
                return;

            float half = size * 0.5f;
            float cos = Mathf.Cos(rotationRad);
            float sin = Mathf.Sin(rotationRad);

            Vector3 right = new Vector3(cos, sin, 0f) * half;
            Vector3 up = new Vector3(-sin, cos, 0f) * half;

            GetTileUV(tile, out float u0, out float v0, out float u1, out float v1);

            AddTexturedQuad(
                pass,
                center - right - up,
                center - right + up,
                center + right + up,
                center + right - up,
                new Vector2(u0, v0),
                new Vector2(u0, v1),
                new Vector2(u1, v1),
                new Vector2(u1, v0),
                color, color, color, color
            );
        }

        private static void AddOrientedSprite(
            MeshPass pass,
            Vector3 center,
            Vector3 forward,
            float halfLength,
            float halfWidth,
            Color color,
            AtlasTile tile)
        {
            if (color.a <= 0.001f)
                return;

            Vector3 right = forward * halfLength;
            Vector3 up = new Vector3(-forward.y, forward.x, 0f) * halfWidth;

            GetTileUV(tile, out float u0, out float v0, out float u1, out float v1);

            AddTexturedQuad(
                pass,
                center - right - up,
                center - right + up,
                center + right + up,
                center + right - up,
                new Vector2(u0, v0),
                new Vector2(u0, v1),
                new Vector2(u1, v1),
                new Vector2(u1, v0),
                color, color, color, color
            );
        }

        private static void AddTexturedQuad(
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

            pass.vertices.Add(p0);
            pass.vertices.Add(p1);
            pass.vertices.Add(p2);
            pass.vertices.Add(p3);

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
        }

        // --------------------------------------------------------------
        // 颜色与轻量随机数工具（零外部状态干扰）
        // --------------------------------------------------------------

        private static Color Brighten(Color c, float amount)
        {
            return Color.Lerp(c, Color.white, Mathf.Clamp01(amount));
        }

        private static Color SaturateAndLift(Color c, float satMult, float lift)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            s = Mathf.Clamp01(s * satMult);
            v = Mathf.Clamp01(Mathf.Max(v, 0.55f) + lift);
            Color res = Color.HSVToRGB(h, s, v);
            res.a = c.a;
            return res;
        }

        private float Next01()
        {
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }

        private float NextRange(float min, float max)
        {
            return min + (max - min) * Next01();
        }
    }
}