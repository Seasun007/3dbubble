using UnityEngine;

namespace HexBubble
{
    public static class BallFlightSolver
    {
        public static bool Step(ref Vector2 position, ref Vector2 direction, float distance, float minX, float maxX, bool bounceEnabled, int maxBounceCount, ref int bounceCount)
        {
            return Step(
                ref position,
                ref direction,
                distance,
                minX,
                maxX,
                bounceEnabled,
                maxBounceCount,
                ref bounceCount,
                out _,
                out _,
                out _,
                out _
            );
        }

        public static bool Step(
            ref Vector2 position,
            ref Vector2 direction,
            float distance,
            float minX,
            float maxX,
            bool bounceEnabled,
            int maxBounceCount,
            ref int bounceCount,
            out bool bouncedWall,
            out Vector2 wallHitPoint,
            out Vector2 wallInwardNormal,
            out bool hitWallLimit)
        {
            bouncedWall = false;
            wallHitPoint = position;
            wallInwardNormal = Vector2.zero;
            hitWallLimit = false;

            if (distance <= 0f || direction.sqrMagnitude < 0.000001f) return false;
            direction.Normalize();
            float remaining = distance;
            int safety = 0;
            const float epsilon = 0.00001f;

            while (remaining > epsilon && safety++ < 20)
            {
                float dx = direction.x * remaining;

                // 没有水平移动时直接前进剩余路程
                if (Mathf.Abs(dx) < 0.000001f)
                {
                    position += direction * remaining;
                    remaining = 0f;
                    break;
                }

                float targetX = position.x + dx;
                bool hitsRight = dx > 0f && targetX > maxX;
                bool hitsLeft = dx < 0f && targetX < minX;

                // 没撞墙，走完剩余路程，退出
                if (!hitsRight && !hitsLeft)
                {
                    position += direction * remaining;
                    remaining = 0f;
                    break;
                }

                // 计算精确撞墙点
                float wallX = hitsRight ? maxX : minX;
                float fraction = Mathf.Clamp01((wallX - position.x) / dx);
                float used = remaining * fraction;

                Vector2 hitPt = position + direction * used;
                hitPt.x = wallX;

                // 若禁止反弹或已达到最大反弹次数，停在墙边并通知外层结束，不再穿墙飞出
                if (!bounceEnabled || maxBounceCount < 0 || bounceCount >= maxBounceCount)
                {
                    position = hitPt;
                    wallHitPoint = hitPt;
                    wallInwardNormal = hitsRight ? Vector2.left : Vector2.right;
                    hitWallLimit = true;
                    remaining = 0f;
                    break;
                }

                if (!bouncedWall)
                {
                    bouncedWall = true;
                    wallHitPoint = hitPt;
                    wallInwardNormal = hitsRight ? Vector2.left : Vector2.right;
                }

                // 移动到撞墙点并消耗已走距离
                position = hitPt;
                remaining -= used;

                // 反弹处理
                direction.x = -direction.x;
                direction.Normalize();
                bounceCount++;

                // 剩余距离极小时仅做微米级内推防卡边，避免产生多余横向残段；
                // 还有剩余距离时下一轮循环会沿精确反弹方向离墙推进。
                if (remaining <= epsilon)
                {
                    position.x = hitsRight ? maxX - epsilon : minX + epsilon;
                    remaining = 0f;
                    break;
                }
            }

            if (remaining > epsilon && !hitWallLimit)
            {
                position += direction * remaining;
            }

            return true;
        }
    }
}