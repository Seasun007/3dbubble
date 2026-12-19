using System;
using System.Collections;
using UnityEngine;

namespace HexBubble
{
    [RequireComponent(typeof(Collider))]
    public class BallView : MonoBehaviour
    {
        [SerializeField] private Renderer targetRenderer;
        private Rigidbody body;
        /// <summary>石头球专用的颜色索引（不参与同色匹配，但可通过打断支撑悬空掉落）。</summary>
        public const int StoneColorIndex = -2;

        public int ColorType { get; private set; } = -1;
        public Rigidbody Body => body;
        public GridPosition GridPosition { get; private set; }
        public bool HasGridPosition { get; private set; }
        public bool IsReleased { get; private set; }
        /// <summary>是否处于锁定障碍状态：首次同色消除只破锁，第二次消除才会掉落。</summary>
        public bool IsLocked { get; private set; }
        /// <summary>是否为石头球障碍：不可同色三消，需打断上方支撑使其悬空掉落。</summary>
        public bool IsStone { get; private set; }

        private GameObject _lockVisualRoot;
        private MeshRenderer _lockShellRenderer;
        private Coroutine _feedbackCoroutine;

        private const string LockOverlayResourcePath = "BallLockOverlay";
        private const string LockShellMaterialResourcePath = "CrystalLockShell";
        private const string StoneOverlayResourcePath = "BallStoneOverlay";
        private static Sprite _sharedLockOverlaySprite;
        private static Sprite _sharedStoneOverlaySprite;
        private static Material _sharedCrystalShellMaterial;

        private string _cachedParentName;

        private void Awake()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            if (targetRenderer == null) targetRenderer = GetComponentInChildren<Renderer>();
            _cachedParentName = transform.parent != null ? transform.parent.name : "null";
        }

        public void Initialize(int typeIndex, Material mat)
        {
            ColorType = typeIndex;
            IsReleased = false;
            if (targetRenderer != null && mat != null) targetRenderer.sharedMaterial = mat;
        }

        public void SetGridPosition(GridPosition position)
        {
            GridPosition = position;
            HasGridPosition = true;
            if (IsStone)
            {
                // 按行列给每颗石头球一个稳定的 3D 朝向，让相邻石球的裂纹各不相同，掉落滚动时自然旋转
                float rx = ((position.Row * 53 + position.Col * 97) % 360);
                float ry = ((position.Row * 131 + position.Col * 41) % 360);
                float rz = ((position.Row * 29 + position.Col * 73) % 360);
                transform.localRotation = Quaternion.Euler(rx, ry, rz);
            }
        }

        public void ClearGridPosition()
        {
            HasGridPosition = false;
        }

        public void MarkReleased()
        {
            StopFeedbackRoutine();
            IsReleased = true;
            SetLocked(false);
            SetStone(false);
            transform.localRotation = Quaternion.identity;
        }

        /// <summary>设置石头球障碍状态（材质已升级为真 3D 裂纹岩石 Shader，不再叠 2D 贴图）。</summary>
        public void SetStone(bool stone)
        {
            IsStone = stone;
            if (stone)
            {
                SetLocked(false);
            }
        }

        /// <summary>播放锁链破碎时的 Q 弹缩放反馈，提升破锁爽感。</summary>
        public void PlayLockBreakFeedback()
        {
            if (!gameObject.activeInHierarchy)
                return;
            StopFeedbackRoutine();
            _feedbackCoroutine = StartCoroutine(LockBreakPunchRoutine());
        }

        /// <summary>播放球撞击石头球时的沉重高频震动反馈。</summary>
        public void PlayStoneHitFeedback()
        {
            if (!gameObject.activeInHierarchy)
                return;
            StopFeedbackRoutine();
            _feedbackCoroutine = StartCoroutine(StoneHitWobbleRoutine());
        }

        private void StopFeedbackRoutine()
        {
            if (_feedbackCoroutine != null)
            {
                StopCoroutine(_feedbackCoroutine);
                _feedbackCoroutine = null;
            }
        }

        private IEnumerator LockBreakPunchRoutine()
        {
            Vector3 baseScale = transform.localScale;
            const float duration = 0.24f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // 迅速弹大到 1.24 倍再回弹收稳
                float wave = Mathf.Sin(t * Mathf.PI * 1.5f) * (1f - t);
                float mul = 1f + wave * 0.26f;
                transform.localScale = baseScale * mul;
                yield return null;
            }
            transform.localScale = baseScale;
            _feedbackCoroutine = null;
        }

        private IEnumerator StoneHitWobbleRoutine()
        {
            Vector3 basePos = transform.position;
            const float duration = 0.22f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (!HasGridPosition || IsReleased)
                    yield break;
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float decay = 1f - t;
                float dx = Mathf.Sin(t * Mathf.PI * 8f) * 0.085f * decay;
                transform.position = basePos + new Vector3(dx, 0f, 0f);
                yield return null;
            }
            if (HasGridPosition && !IsReleased)
                transform.position = basePos;
            _feedbackCoroutine = null;
        }

        public static Sprite ResolveStoneOverlaySprite()
        {
            if (_sharedStoneOverlaySprite != null)
                return _sharedStoneOverlaySprite;

            _sharedStoneOverlaySprite = Resources.Load<Sprite>(StoneOverlayResourcePath);
            if (_sharedStoneOverlaySprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(StoneOverlayResourcePath);
                if (tex != null)
                {
                    _sharedStoneOverlaySprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    _sharedStoneOverlaySprite.name = "BallStoneOverlay(Runtime)";
                }
            }

            return _sharedStoneOverlaySprite;
        }

        /// <summary>设置球体的锁定障碍状态并同步真 3D 透明冰晶保护壳表现。</summary>
        public void SetLocked(bool locked)
        {
            IsLocked = locked;
            if (locked)
            {
                EnsureLockVisual();
                if (_lockVisualRoot != null)
                    _lockVisualRoot.SetActive(true);
            }
            else if (_lockVisualRoot != null)
            {
                _lockVisualRoot.SetActive(false);
            }
        }

        /// <summary>尝试打破当前球体上的锁（仅在 IsLocked==true 时生效并返回 true）。</summary>
        public bool TryBreakLock()
        {
            if (!IsLocked)
                return false;

            SetLocked(false);
            return true;
        }

        private void EnsureLockVisual()
        {
            if (_lockVisualRoot != null)
                return;

            MeshFilter srcFilter = GetComponentInChildren<MeshFilter>();
            if (srcFilter == null || srcFilter.sharedMesh == null)
                return;

            Material shellMat = ResolveCrystalShellMaterial();
            if (shellMat == null)
                return;

            // 真 3D 透明水晶/冰晶保护壳：直接复用球体 3D 网格套在外部 1.11 倍处，零贴纸感 + GPU Instancing 合批
            _lockVisualRoot = new GameObject("CrystalLockShellVisual");
            _lockVisualRoot.layer = gameObject.layer;
            _lockVisualRoot.transform.SetParent(transform, false);
            _lockVisualRoot.transform.localPosition = Vector3.zero;
            _lockVisualRoot.transform.localRotation = Quaternion.identity;
            _lockVisualRoot.transform.localScale = Vector3.one * 1.11f;

            MeshFilter mf = _lockVisualRoot.AddComponent<MeshFilter>();
            mf.sharedMesh = srcFilter.sharedMesh;

            _lockShellRenderer = _lockVisualRoot.AddComponent<MeshRenderer>();
            _lockShellRenderer.sharedMaterial = shellMat;
            _lockShellRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _lockShellRenderer.receiveShadows = false;

            _lockVisualRoot.SetActive(false);
        }

        private static Material ResolveCrystalShellMaterial()
        {
            if (_sharedCrystalShellMaterial != null)
                return _sharedCrystalShellMaterial;

            _sharedCrystalShellMaterial = Resources.Load<Material>(LockShellMaterialResourcePath);
            if (_sharedCrystalShellMaterial == null)
            {
                Shader shader = Shader.Find("Custom/CrystalLockShell");
                if (shader != null)
                {
                    _sharedCrystalShellMaterial = new Material(shader);
                    _sharedCrystalShellMaterial.name = "CrystalLockShell(Runtime)";
                    _sharedCrystalShellMaterial.enableInstancing = true;
                }
            }

            return _sharedCrystalShellMaterial;
        }

        public static Sprite ResolveLockOverlaySprite()
        {
            if (_sharedLockOverlaySprite != null)
                return _sharedLockOverlaySprite;

            _sharedLockOverlaySprite = Resources.Load<Sprite>(LockOverlayResourcePath);
            if (_sharedLockOverlaySprite == null)
            {
                // Sprite 类型加载失败时兜底尝试 Texture（某些导入配置下可能没有切到 Sprite）
                Texture2D tex = Resources.Load<Texture2D>(LockOverlayResourcePath);
                if (tex != null)
                {
                    _sharedLockOverlaySprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    _sharedLockOverlaySprite.name = "BallLockOverlay(Runtime)";
                }
            }

            return _sharedLockOverlaySprite;
        }

        /// <summary>
        /// 统一将刚体安全复位为 Kinematic，切回 Discrete 碰撞检测并清除残余速度与插值。
        /// </summary>
        public void ResetBodyToKinematic(bool detectCollisions = true)
        {
            if (body == null)
                body = GetComponent<Rigidbody>();

            if (body == null)
                return;

            if (body.isKinematic)
                body.isKinematic = false;

            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.interpolation = RigidbodyInterpolation.None;
            body.detectCollisions = detectCollisions;
            body.isKinematic = true;
        }

        private void OnDestroy()
        {

            if (!Application.isPlaying) return;
            if (Time.frameCount <= 1) return; 
    string path = gameObject.name;
    Transform t = transform.parent;
    while (t != null) { path = t.name + "/" + path; t = t.parent; }
    Debug.LogWarning($"[OnDestroy] frame={Time.frameCount} path={path} HasGridPos={HasGridPosition} GridPos={GridPosition}", gameObject);
        }
    }
}