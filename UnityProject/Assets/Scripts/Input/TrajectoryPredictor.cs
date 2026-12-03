using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    [RequireComponent(typeof(LineRenderer))]
    public class TrajectoryPredictor : MonoBehaviour
    {
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private LineRenderer line;
        [SerializeField] private float sampleDistance = 0.2f;
        [SerializeField] private int maxSamples = 100;
        [SerializeField] private float minX = -4f;
        [SerializeField] private float maxX = 4f;
        [SerializeField] private bool bounceEnabled = true;
        [SerializeField] private int maxBounceCount = 3;

        private readonly List<Vector3> points = new List<Vector3>(128);

        private void Awake() { if (line == null) line = GetComponent<LineRenderer>(); Hide(); }

        public void Show(Vector2 start, Vector2 direction)
        {
            if (planeController == null || line == null || direction.sqrMagnitude < 0.0001f) { Hide(); return; }
            Vector2 position = start; direction.Normalize(); int bounces = 0;
            points.Clear(); points.Add(planeController.PlaneToWorld(position));

            for (int i = 0; i < maxSamples; i++)
            {
                BallFlightSolver.Step(ref position, ref direction, sampleDistance, minX, maxX, bounceEnabled, maxBounceCount, ref bounces);
                points.Add(planeController.PlaneToWorld(position));
            }
            line.positionCount = points.Count; line.SetPositions(points.ToArray()); line.enabled = true;
        }

        public void Hide() { if (line != null) { line.positionCount = 0; line.enabled = false; } }
    }
}