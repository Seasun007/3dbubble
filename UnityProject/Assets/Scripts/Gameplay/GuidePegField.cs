using System;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 在木板斜坡下方布置 4 个木桩导流柱，把滚落下来的球弹散分流进下方篮筐，同时绕开发射器中心。
    /// 木桩位于 Default 层，仅对 FallingBall 层产生物理碰撞，不阻挡瞄准线或已发射飞行球。
    /// </summary>
    [ExecuteAlways]
    public class GuidePegField : MonoBehaviour
    {
        [Serializable]
        public struct PegLayoutItem
        {
            [Tooltip("相对木板中心线的横向位置（左负右正）")]
            public float lateralX;

            [Tooltip("相对发射口沿斜坡向上的距离（越大越靠上）")]
            public float upFromMuzzle;
        }

        [Header("场景引用")]
        [SerializeField] private Transform boardTransform;
        [SerializeField] private Transform launcherMuzzle;

        [Header("外观材质")]
        [SerializeField] private Material pegBodyMaterial;
        [SerializeField] private Material pegCapMaterial;

        [Header("4个木桩排布（左外、左内、右内、右外）")]
        [SerializeField]
        private PegLayoutItem[] pegs = new PegLayoutItem[]
        {
            new PegLayoutItem { lateralX = -7.8f, upFromMuzzle = 1.8f },
            new PegLayoutItem { lateralX = -4.1f, upFromMuzzle = 3.9f },
            new PegLayoutItem { lateralX =  4.1f, upFromMuzzle = 3.9f },
            new PegLayoutItem { lateralX =  7.8f, upFromMuzzle = 1.8f }
        };

        [Header("木桩尺寸与物理参数")]
        [SerializeField, Min(0.2f)] private float pegDiameter = 1.05f;
        [SerializeField, Min(0.4f)] private float pegHeight = 1.35f;
        [SerializeField, Min(0f)] private float embedDepth = 0.15f;
        [SerializeField, Range(0f, 1f)] private float pegBounciness = 0.72f;
        [SerializeField, Min(0f)] private float lateralDeflectBoost = 2.4f;
        [SerializeField, Min(0f)] private float outwardHopBoost = 0.85f;
        [SerializeField] private bool castShadows = false;
        [SerializeField] private bool receiveShadows = false;

        private const string RootObjectName = "GuidePegs(Generated)";

        private Transform pegRoot;
        private PhysicMaterial pegPhysicMaterial;
        private bool pendingRebuild;

        private void OnEnable()
        {
            RebuildPegs();
        }

        private void OnDisable()
        {
            ClearPegs();
        }

        private void OnDestroy()
        {
            ClearPegs();

            if (pegPhysicMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(pegPhysicMaterial);
                else
                    DestroyImmediate(pegPhysicMaterial);
                pegPhysicMaterial = null;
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
                RebuildPegs();
            }
        }

        [ContextMenu("刷新木桩布局")]
        public void RebuildPegs()
        {
            ClearPegs();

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

            Vector3 boardUp = boardTransform.up.normalized;
            Vector3 boardRight = boardTransform.right.normalized;
            Vector3 boardNormal = -boardTransform.forward.normalized;

            float boardHalfThickness = Mathf.Abs(boardTransform.lossyScale.z) * 0.5f;
            Vector3 boardTopRef = boardTransform.position + boardNormal * boardHalfThickness;

            // 用发射口在斜板上的投影点作为纵向基准，确保木桩始终紧贴发射口上方导流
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

            if (!Application.isPlaying)
                rootGo.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable | HideFlags.HideInHierarchy;

            pegRoot = rootGo.transform;

            PhysicMaterial physMat = GetOrCreatePhysicMaterial();
            Quaternion pegRotation = boardTransform.rotation * Quaternion.Euler(-90f, 0f, 0f);
            float centerNormalOffset = pegHeight * 0.5f - embedDepth;

            if (pegs == null)
                return;

            for (int i = 0; i < pegs.Length; i++)
            {
                PegLayoutItem item = pegs[i];
                Vector3 worldPos =
                    slopeOrigin +
                    boardRight * item.lateralX +
                    boardUp * item.upFromMuzzle +
                    boardNormal * centerNormalOffset;

                CreateSinglePeg(i + 1, worldPos, pegRotation, physMat);
            }
        }

        private void CreateSinglePeg(
            int index,
            Vector3 worldPos,
            Quaternion worldRot,
            PhysicMaterial physMat)
        {
            GameObject peg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            peg.name = $"GuidePeg_{index}";
            peg.layer = 0; // Default 层：挡住 FallingBall，不影响 GridBall 层射线瞄准
            peg.transform.SetParent(pegRoot, false);
            peg.transform.position = worldPos;
            peg.transform.rotation = worldRot;
            peg.transform.localScale = new Vector3(pegDiameter, pegHeight * 0.5f, pegDiameter);

            if (!Application.isPlaying)
                peg.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable | HideFlags.HideInHierarchy;

            Renderer bodyRenderer = peg.GetComponent<Renderer>();
            if (bodyRenderer != null)
            {
                bodyRenderer.shadowCastingMode = castShadows
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                bodyRenderer.receiveShadows = receiveShadows;
                if (pegBodyMaterial != null)
                    bodyRenderer.sharedMaterial = pegBodyMaterial;
            }

            Collider col = peg.GetComponent<Collider>();
            if (col != null)
                col.sharedMaterial = physMat;

            GuidePegBumper bumper = peg.AddComponent<GuidePegBumper>();
            bumper.Configure(lateralDeflectBoost, outwardHopBoost);

            // 顶部圆润高亮黄帽，贴近截图中亮黄导流钉质感
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cap.name = "Cap";
            cap.transform.SetParent(peg.transform, false);
            cap.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            cap.transform.localRotation = Quaternion.identity;
            cap.transform.localScale = new Vector3(1.14f, 0.42f / Mathf.Max(0.2f, pegHeight * 0.5f), 1.14f);

            if (!Application.isPlaying)
                cap.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable | HideFlags.HideInHierarchy;

            Collider capCol = cap.GetComponent<Collider>();
            if (capCol != null)
            {
                if (Application.isPlaying)
                    Destroy(capCol);
                else
                    DestroyImmediate(capCol);
            }

            Renderer capRenderer = cap.GetComponent<Renderer>();
            if (capRenderer != null)
            {
                capRenderer.shadowCastingMode = castShadows
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                capRenderer.receiveShadows = receiveShadows;
                Material resolvedCap = pegCapMaterial != null ? pegCapMaterial : pegBodyMaterial;
                if (resolvedCap != null)
                    capRenderer.sharedMaterial = resolvedCap;
            }

            // 底部一圈窄底座环，让木桩看起来稳稳嵌在木板上
            GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            collar.name = "BaseCollar";
            collar.transform.SetParent(peg.transform, false);
            collar.transform.localPosition = new Vector3(0f, -0.78f, 0f);
            collar.transform.localRotation = Quaternion.identity;
            collar.transform.localScale = new Vector3(1.18f, 0.16f, 1.18f);

            if (!Application.isPlaying)
                collar.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable | HideFlags.HideInHierarchy;

            Collider collarCol = collar.GetComponent<Collider>();
            if (collarCol != null)
            {
                if (Application.isPlaying)
                    Destroy(collarCol);
                else
                    DestroyImmediate(collarCol);
            }

            Renderer collarRenderer = collar.GetComponent<Renderer>();
            if (collarRenderer != null)
            {
                collarRenderer.shadowCastingMode = castShadows
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                collarRenderer.receiveShadows = receiveShadows;
                if (pegBodyMaterial != null)
                    collarRenderer.sharedMaterial = pegBodyMaterial;
            }
        }

        private PhysicMaterial GetOrCreatePhysicMaterial()
        {
            if (pegPhysicMaterial == null)
            {
                pegPhysicMaterial = new PhysicMaterial("GuidePegPhysics(Runtime)")
                {
                    dynamicFriction = 0.01f,
                    staticFriction = 0f,
                    frictionCombine = PhysicMaterialCombine.Minimum,
                    bounceCombine = PhysicMaterialCombine.Maximum
                };
            }

            pegPhysicMaterial.bounciness = pegBounciness;
            return pegPhysicMaterial;
        }

        private void ClearPegs()
        {
            Transform existing = pegRoot != null ? pegRoot : transform.Find(RootObjectName);
            pegRoot = null;

            if (existing == null)
                return;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Transform activeTr = UnityEditor.Selection.activeTransform;
                if (activeTr != null && (activeTr == existing || activeTr.IsChildOf(existing)))
                    UnityEditor.Selection.activeGameObject = gameObject;
            }
#endif

            if (Application.isPlaying)
                Destroy(existing.gameObject);
            else
                DestroyImmediate(existing.gameObject);
        }
    }
}
