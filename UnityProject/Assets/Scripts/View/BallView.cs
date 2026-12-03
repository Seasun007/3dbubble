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