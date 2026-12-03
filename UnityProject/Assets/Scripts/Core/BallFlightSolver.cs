using UnityEngine;

namespace HexBubble
{
    public static class BallFlightSolver
    {
        public static bool Step(ref Vector2 position, ref Vector2 direction, float distance, float minX, float maxX, bool bounceEnabled, int maxBounceCount, ref int bounceCount)
        {
            if (distance <= 0f || direction.sqrMagnitude < 0.000001f) return false;
            direction.Normalize();
            float remaining = distance;
            int safety = 0;

            while (remaining > 0.0001f && safety++ < 4)
            {
                float dx = direction.x * remaining;
                if (!bounceEnabled || maxBounceCount < 0 || bounceCount >= maxBounceCount || Mathf.Abs(dx) < 0.000001f)
                {
                    position += direction * remaining; break;
                }

                float targetX = position.x + dx;
                bool hitsRight = dx > 0f && targetX > maxX;
                bool hitsLeft = dx < 0f && targetX < minX;

                if (!hitsRight && !hitsLeft) { position += direction * remaining; break; }

                float wallX = hitsRight ? maxX : minX;
                float fraction = Mathf.Clamp01((wallX - position.x) / dx);
                float used = remaining * fraction;

                position += direction * used;
                remaining -= used;
                direction.x = -direction.x;
                direction.Normalize();
                bounceCount++;
                position.x = hitsRight ? maxX - 0.0001f : minX + 0.0001f;
            }
            return true;
        }
    }
}