using UnityEngine;

namespace HexBubble
{
    public class AimPlaneController : MonoBehaviour
    {
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Transform aimPlane;
        [SerializeField] private float maxRayDistance = 500f;
        public Transform AimPlane => aimPlane;

        private void Awake()
        {
            if (aimCamera == null) aimCamera = Camera.main;
            if (aimPlane == null) aimPlane = transform;
        }

        public bool TryGetPlanePoint(Vector2 screenPosition, out Vector2 localPoint)
        {
            localPoint = Vector2.zero;
            if (aimCamera == null || aimPlane == null) return false;

            Ray ray = aimCamera.ScreenPointToRay(screenPosition);
            Plane plane = new Plane(aimPlane.forward, aimPlane.position);

            if (!plane.Raycast(ray, out float enter) || enter < 0f || enter > maxRayDistance) return false;
            Vector3 worldPoint = ray.GetPoint(enter);
            Vector3 local = aimPlane.InverseTransformPoint(worldPoint);
            localPoint = new Vector2(local.x, local.y);
            return true;
        }

        public Vector3 PlaneToWorld(Vector2 localPoint) => aimPlane.TransformPoint(new Vector3(localPoint.x, localPoint.y, 0f));
        public Vector2 WorldToPlane(Vector3 worldPoint) { Vector3 local = aimPlane.InverseTransformPoint(worldPoint); return new Vector2(local.x, local.y); }
    }
}