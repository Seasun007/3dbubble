using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 在斜坡木板底部生成 3 个与参考图一致的编织木筐：
    /// - 视觉上使用拆分为「后腔内壁 (Back)」与「前编织面 (Front)」的双层 Sprite：
    ///   球滚落时在 Back 之前、Front 之后进入筐口内部，呈现真实的“掉进框里”立体遮挡；
    /// - 物理上采用无后壁阻挡的 3D U 型碰撞体（左右木隔板 + 前挡沿 + 底板 + 圆弧顶柱），
    ///   球撞到筐沿/隔板会真实弹开或滑入邻近木筐，进入筐内 CatchTrigger 即收集并触发 Q 弹动画；
    /// - 另在最下方与左侧熊猫遮挡区背后保留兜底全宽收集区，保证不会漏球。
    /// </summary>
    [ExecuteAlways]
    public class BasketCrateField : MonoBehaviour
    {
        [Header("核心引用")]
        [SerializeField] private Transform boardTransform;
        [SerializeField] private Transform launcherMuzzle;
        [SerializeField] private BallPool pool;
        [SerializeField] private BonusBallManager bonusManager;

        [Header("前后分层篮筐贴图")]
        [SerializeField] private Sprite crateBackSprite;
        [SerializeField] private Sprite crateFrontSprite;

        [Header("3个篮筐排布（贴合底部 UI 熊猫右侧与前景草丛）")]
        [SerializeField] private float[] crateLateralX = new float[] { -3.1f, 1.5f, 6.1f };
        [SerializeField, Min(0f)] private float downFromMuzzle = 6.0f;
        [SerializeField] private float backBoardNormalOffset = 0.02f;
        [SerializeField, Min(0.6f)] private float frontCameraOffset = 1.25f;
        [SerializeField, Range(0.8f, 1.4f)] private float slopeAspectStretchY = 1.12f;

        [Header("物理框尺寸与弹性")]
        [SerializeField, Min(1f)] private float crateWidth = 4.30f;
        [SerializeField, Min(1f)] private float crateHeight = 2.62f;
        [SerializeField, Min(0.8f)] private float cratePocketDepth = 1.35f;
        [SerializeField, Min(0.1f)] private float wallThickness = 0.28f;
        [SerializeField, Range(0f, 1f)] private float rimBounciness = 0.45f;

        [Header("兜底全宽收集区（防止边缘或左下角熊猫背后漏球）")]
        [SerializeField] private float fallbackDownFromMuzzle = 8.8f;
        [SerializeField, Min(10f)] private float fallbackWidth = 28f;

        private const string RootObjectName = "BasketCrates3D(Generated)";

        private Transform generatedRoot;
        private PhysicMaterial cratePhysicMaterial;
        private bool pendingRebuild;

        private void OnEnable()
        {
            RebuildCrates();
        }

        private void OnDisable()
        {
            ClearCrates();
        }

        private void OnDestroy()
        {
            ClearCrates();

            if (cratePhysicMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(cratePhysicMaterial);
                else
                    DestroyImmediate(cratePhysicMaterial);
                cratePhysicMaterial = null;
            }
        }

        private void OnValidate()
        {
            pendingRebuild = true;
        }

        private void Update()
        {
            if (pendingRebuild)
            {
                pendingRebuild = false;
                RebuildCrates();
            }
        }

        [ContextMenu("刷新 3D 篮筐布局")]
        public void RebuildCrates()
        {
            ClearCrates();

            if (boardTransform == null)
            {
                GameObject boardObj = GameObject.Find("wooden shooting platform");
                if (boardObj != null)
                    boardTransform = boardObj.transform;
            }

            if (boardTransform == null)
                return;

            if (launcherMuzzle == null)
            {
                BallLauncher launcher = FindObjectOfType<BallLauncher>();
                if (launcher != null)
                {
                    Transform found = launcher.transform.Find("LauncherMuzzle");
                    launcherMuzzle = found != null ? found : launcher.transform;
                }
            }

            if (pool == null)
                pool = FindObjectOfType<BallPool>();

            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            Vector3 boardUp = boardTransform.up.normalized;
            Vector3 boardRight = boardTransform.right.normalized;
            Vector3 boardNormal = -boardTransform.forward.normalized;

            float boardHalfThickness = Mathf.Abs(boardTransform.lossyScale.z) * 0.5f;
            Vector3 boardTopRef = boardTransform.position + boardNormal * boardHalfThickness;

            Vector3 muzzleWorld = launcherMuzzle != null
                ? launcherMuzzle.position
                : boardTopRef - boardUp * 19.6f;

            float muzzleSlopeCoord = Vector3.Dot(muzzleWorld - boardTopRef, boardUp);
            Vector3 slopeOrigin = boardTopRef + boardUp * muzzleSlopeCoord;

            GameObject rootGo = new GameObject(RootObjectName);
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = Vector3.zero;
            rootGo.transform.localRotation = Quaternion.identity;
            rootGo.transform.localScale = Vector3.one;
            MarkEditorTransient(rootGo);

            generatedRoot = rootGo.transform;

            Camera mainCam = Camera.main;
            Vector3 camPos = mainCam != null ? mainCam.transform.position : new Vector3(0f, 0f, -30f);

            PhysicMaterial physMat = GetOrCreatePhysicMaterial();

            if (crateLateralX != null)
            {
                for (int i = 0; i < crateLateralX.Length; i++)
                {
                    Vector3 boardAnchor =
                        slopeOrigin +
                        boardRight * crateLateralX[i] -
                        boardUp * downFromMuzzle +
                        boardNormal * backBoardNormalOffset;

                    CreateSingleCrate(i + 1, boardAnchor, boardTransform.rotation, camPos, physMat);
                }
            }

            Vector3 fallbackPos =
                slopeOrigin -
                boardUp * fallbackDownFromMuzzle +
                boardNormal * 0.5f;
            CreateFallbackCatcher(fallbackPos, boardTransform.rotation);
        }

        private void CreateSingleCrate(
            int index,
            Vector3 boardAnchor,
            Quaternion boardRot,
            Vector3 camPos,
            PhysicMaterial physMat)
        {
            GameObject crateGo = new GameObject($"BasketCrate_{index}");
            crateGo.layer = 0; // Default 层：仅与 FallingBall 碰撞，不挡发射球和瞄准线
            crateGo.transform.SetParent(generatedRoot, false);
            crateGo.transform.position = boardAnchor;
            crateGo.transform.rotation = boardRot;
            MarkEditorTransient(crateGo);

            // 1. 视觉根节点：与斜板同向贴合（Back 紧贴板面处于球后方，Front 沿相机视线前移并透视缩放到完全重合）
            GameObject visualGo = new GameObject("VisualRoot");
            visualGo.layer = 0;
            visualGo.transform.SetParent(crateGo.transform, false);
            visualGo.transform.position = boardAnchor;
            visualGo.transform.rotation = boardRot;
            MarkEditorTransient(visualGo);

            BasketCrateBounce bounce = visualGo.AddComponent<BasketCrateBounce>();
            BuildSplitCrateSprites(visualGo.transform, boardAnchor, camPos);
            bounce.CacheBaseTransform();

            // 2. 物理碰撞体（贴合倾斜木板，无后壁阻挡！球顺斜坡直接滑进筐内，撞左右/前框可真物理弹开）
            GameObject physicsGo = new GameObject("PhysicsColliders");
            physicsGo.layer = 0;
            physicsGo.transform.SetParent(crateGo.transform, false);
            physicsGo.transform.localPosition = Vector3.zero;
            physicsGo.transform.localRotation = Quaternion.identity;
            MarkEditorTransient(physicsGo);
            BuildOpenPocketPhysics(physicsGo.transform, physMat);

            // 3. 筐内收集触发器（球真正进入框腔下半段再收集并触发此筐 Q 弹）
            GameObject triggerGo = new GameObject("CatchTrigger");
            triggerGo.layer = 0;
            triggerGo.transform.SetParent(crateGo.transform, false);
            triggerGo.transform.localPosition = new Vector3(0f, crateHeight * 0.34f, -cratePocketDepth * 0.5f);
            triggerGo.transform.localRotation = Quaternion.identity;
            MarkEditorTransient(triggerGo);

            BoxCollider triggerBox = triggerGo.AddComponent<BoxCollider>();
            triggerBox.isTrigger = true;
            triggerBox.size = new Vector3(
                Mathf.Max(0.4f, crateWidth - wallThickness * 2f - 0.14f),
                Mathf.Max(0.4f, crateHeight * 0.54f),
                cratePocketDepth + 0.45f);

            BasketController basket = triggerGo.AddComponent<BasketController>();
            basket.Configure(pool, bonusManager, bounce);
        }

        private void BuildSplitCrateSprites(Transform visualRoot, Vector3 boardAnchor, Vector3 camPos)
        {
            float baseScale = 1f;
            if (crateFrontSprite != null && crateFrontSprite.bounds.size.x > 0.001f)
                baseScale = crateWidth / crateFrontSprite.bounds.size.x;
            else if (crateBackSprite != null && crateBackSprite.bounds.size.x > 0.001f)
                baseScale = crateWidth / crateBackSprite.bounds.size.x;

            Vector3 baseScaleVec = new Vector3(baseScale, baseScale * slopeAspectStretchY, baseScale);

            // Back Sprite：紧贴板面后方，使球在其前面滚过
            CreateSpriteLayer("SpriteBack", visualRoot, crateBackSprite, Vector3.zero, baseScaleVec, sortingOrder: 1);

            // Front Sprite：沿相机视线前移 frontCameraOffset（越过球半径 0.5），并按距离比缩放到屏幕零视差对齐
            Vector3 visualCenterWorld = visualRoot.TransformPoint(new Vector3(0f, crateHeight * 0.48f, 0f));
            Vector3 toCam = camPos - visualCenterWorld;
            float dist = Mathf.Max(2f, toCam.magnitude);
            Vector3 dirToCam = toCam / dist;

            float clampedOffset = Mathf.Min(frontCameraOffset, dist * 0.4f);
            float perspectiveScale = (dist - clampedOffset) / dist;
            Vector3 frontLocalOffset = visualRoot.InverseTransformVector(dirToCam * clampedOffset);

            CreateSpriteLayer("SpriteFront", visualRoot, crateFrontSprite, frontLocalOffset, baseScaleVec * perspectiveScale, sortingOrder: 3);
        }

        private static void CreateSpriteLayer(
            string name,
            Transform parent,
            Sprite sprite,
            Vector3 localPos,
            Vector3 scale,
            int sortingOrder)
        {
            GameObject go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
            MarkEditorTransient(go);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
        }

        private void BuildOpenPocketPhysics(Transform parent, PhysicMaterial physMat)
        {
            // 注意：在 boardRot 下，+Y 沿斜坡向上，-Z 为板面法线朝向相机！
            float w = crateWidth;
            float h = crateHeight;
            float d = cratePocketDepth;
            float t = wallThickness;
            float zMid = -d * 0.5f;

            // 左右木隔板与底板、前挡板（不放后壁 ColBack，让斜坡来球畅通无阻直接滚进筐口）
            AddBoxCollider("ColLeft", parent, new Vector3(-w * 0.5f + t * 0.45f, h * 0.48f, zMid), new Vector3(t, h * 0.92f, d), physMat);
            AddBoxCollider("ColRight", parent, new Vector3(w * 0.5f - t * 0.45f, h * 0.48f, zMid), new Vector3(t, h * 0.92f, d), physMat);
            AddBoxCollider("ColFloor", parent, new Vector3(0f, t * 0.5f, zMid), new Vector3(w, t, d), physMat);
            AddBoxCollider("ColFront", parent, new Vector3(0f, h * 0.42f, -d + t * 0.5f), new Vector3(w, h * 0.84f, t), physMat);

            // 左右木隔板顶部圆弧帽：球撞到隔板顶端或筐缝时自动向左右侧弹滑进对应篮筐，不卡在隔板顶面
            float capRadius = 0.22f;
            GameObject capLeft = AddCapsuleCollider("RimCapLeft", parent, new Vector3(-w * 0.5f + t * 0.45f, h * 0.94f, zMid), 2, capRadius, d, physMat);
            GameObject capRight = AddCapsuleCollider("RimCapRight", parent, new Vector3(w * 0.5f - t * 0.45f, h * 0.94f, zMid), 2, capRadius, d, physMat);

            GuidePegBumper leftDeflect = capLeft.AddComponent<GuidePegBumper>();
            leftDeflect.Configure(1.8f, 0.2f, 1f);
            GuidePegBumper rightDeflect = capRight.AddComponent<GuidePegBumper>();
            rightDeflect.Configure(1.8f, 0.2f, 1f);
        }

        private void CreateFallbackCatcher(Vector3 worldPos, Quaternion worldRot)
        {
            GameObject fallback = new GameObject("CatchAllFallbackTrigger");
            fallback.layer = 0;
            fallback.transform.SetParent(generatedRoot, false);
            fallback.transform.position = worldPos;
            fallback.transform.rotation = worldRot;
            MarkEditorTransient(fallback);

            BoxCollider box = fallback.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(fallbackWidth, 4.5f, 10f);

            BasketController basket = fallback.AddComponent<BasketController>();
            basket.Configure(pool, bonusManager, null);
        }

        private void AddBoxCollider(string name, Transform parent, Vector3 localPos, Vector3 size, PhysicMaterial physMat)
        {
            GameObject go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            MarkEditorTransient(go);

            BoxCollider col = go.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.size = size;
            col.sharedMaterial = physMat;
        }

        private GameObject AddCapsuleCollider(string name, Transform parent, Vector3 localPos, int direction, float radius, float height, PhysicMaterial physMat)
        {
            GameObject go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            MarkEditorTransient(go);

            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.isTrigger = false;
            col.direction = direction;
            col.radius = radius;
            col.height = height;
            col.sharedMaterial = physMat;
            return go;
        }

        private PhysicMaterial GetOrCreatePhysicMaterial()
        {
            if (cratePhysicMaterial == null)
            {
                cratePhysicMaterial = new PhysicMaterial("BasketCratePhysics(Runtime)")
                {
                    dynamicFriction = 0.04f,
                    staticFriction = 0.02f,
                    frictionCombine = PhysicMaterialCombine.Minimum,
                    bounceCombine = PhysicMaterialCombine.Maximum
                };
            }

            cratePhysicMaterial.bounciness = rimBounciness;
            return cratePhysicMaterial;
        }

        private void ClearCrates()
        {
            Transform existing = generatedRoot != null ? generatedRoot : transform.Find(RootObjectName);
            generatedRoot = null;

            if (existing == null)
                return;

#if UNITY_EDITOR
            if (!Application.isPlaying)
                RedirectEditorSelectionIfInside(existing);
#endif

            if (Application.isPlaying)
                Destroy(existing.gameObject);
            else
                DestroyImmediate(existing.gameObject);
        }

#if UNITY_EDITOR
        private void RedirectEditorSelectionIfInside(Transform root)
        {
            Transform activeTr = UnityEditor.Selection.activeTransform;
            if (activeTr != null && (activeTr == root || activeTr.IsChildOf(root)))
            {
                UnityEditor.Selection.activeGameObject = gameObject;
                return;
            }

            Object[] objs = UnityEditor.Selection.objects;
            if (objs == null || objs.Length == 0)
                return;

            for (int i = 0; i < objs.Length; i++)
            {
                Transform tr = null;
                if (objs[i] is GameObject go)
                    tr = go.transform;
                else if (objs[i] is Component comp)
                    tr = comp.transform;

                if (tr != null && (tr == root || tr.IsChildOf(root)))
                {
                    UnityEditor.Selection.activeGameObject = gameObject;
                    return;
                }
            }
        }
#endif

        private static void MarkEditorTransient(GameObject go)
        {
            if (!Application.isPlaying && go != null)
                go.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable | HideFlags.HideInHierarchy;
        }
    }
}
