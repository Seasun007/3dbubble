using System;
using UnityEngine;

namespace HexBubble
{
    [RequireComponent(typeof(Collider))]
    public class BallView : MonoBehaviour
    {
        [SerializeField] private Renderer targetRenderer;
        private Rigidbody body;
        public int ColorType { get; private set; } = -1;
        public Rigidbody Body => body;
        public GridPosition GridPosition { get; private set; }
        public bool HasGridPosition { get; private set; }
        public bool IsReleased { get; private set; }
        /// <summary>是否处于锁定障碍状态：首次同色消除只破锁，第二次消除才会掉落。</summary>
        public bool IsLocked { get; private set; }

        private GameObject _lockVisualRoot;
        private SpriteRenderer _lockSpriteRenderer;

        private const string LockOverlayResourcePath = "BallLockOverlay";
        private static Sprite _sharedLockOverlaySprite;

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
        }

        public void ClearGridPosition()
        {
            HasGridPosition = false;
        }

        public void MarkReleased()
        {
            IsReleased = true;
            SetLocked(false);
        }

        /// <summary>设置球体的锁定障碍状态并同步 3D 锁链/挂锁视觉表现。</summary>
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

            Sprite overlaySprite = ResolveLockOverlaySprite();
            if (overlaySprite == null)
            {
                Debug.LogWarning("[BallView] 找不到 Resources/BallLockOverlay.png，锁链障碍将不可见。");
                return;
            }

            _lockVisualRoot = new GameObject("LockObstacleVisual");
            _lockVisualRoot.transform.SetParent(transform, false);
            _lockVisualRoot.transform.localPosition = Vector3.zero;
            _lockVisualRoot.transform.localRotation = Quaternion.identity;
            _lockVisualRoot.transform.localScale = Vector3.one;

            GameObject spriteObj = new GameObject("LockOverlay");
            spriteObj.layer = gameObject.layer;
            spriteObj.transform.SetParent(_lockVisualRoot.transform, false);
            spriteObj.transform.localPosition = new Vector3(0f, 0f, -0.42f);
            spriteObj.transform.localRotation = Quaternion.identity;
            // 球半径 0.5（SphereCollider m_Radius=0.5），原图 512px，
            // 这里控制在略大于球的尺寸，让锁链完整包裹球体且不遮住球色太多。
            spriteObj.transform.localScale = Vector3.one * 1.05f;

            _lockSpriteRenderer = spriteObj.AddComponent<SpriteRenderer>();
            _lockSpriteRenderer.sprite = overlaySprite;
            _lockSpriteRenderer.color = Color.white;
            _lockSpriteRenderer.sortingOrder = 10;
            _lockSpriteRenderer.sharedMaterial = EnsureLockSpriteMaterial(_lockSpriteRenderer.sharedMaterial);

            _lockVisualRoot.SetActive(false);
        }

        private static Material EnsureLockSpriteMaterial(Material defaultMaterial)
        {
            // 使用 Sprites/Default 渲染（支持透明），并放到透明队列，确保在球体之后绘制
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
                return defaultMaterial;

            Material mat = new Material(shader);
            mat.name = "BallLockOverlayMat(Runtime)";
            mat.renderQueue = 3000;
            if (mat.HasProperty("_ZWrite"))
                mat.SetInt("_ZWrite", 0);
            return mat;
        }

        private static Sprite ResolveLockOverlaySprite()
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