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