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

            // 放宽 safety 上限
            while (remaining > 0.0001f && safety++ < 20)
            {
                float dx = direction.x * remaining;

                // 如果关闭了反弹，或者反弹次数达到上限，或者没有水平移动
                // ★ 注意：这里直接走完剩余路程，并把 remaining 清零
                if (!bounceEnabled || maxBounceCount < 0 || bounceCount >= maxBounceCount || Mathf.Abs(dx) < 0.000001f)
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

                // 计算撞墙点
                float wallX = hitsRight ? maxX : minX;
                float fraction = Mathf.Clamp01((wallX - position.x) / dx);
                float used = remaining * fraction;

                // 移动到撞墙点
                position += direction * used;
                remaining -= used;

                // 反弹处理
                direction.x = -direction.x;
                direction.Normalize();
                bounceCount++;

                // 往墙内微调一点，防止卡在边界
                position.x = hitsRight ? maxX - 0.0001f : minX + 0.0001f;
            }

            // ★ 保险：如果循环意外结束但还有剩余路程，强制走完
            if (remaining > 0.0001f)
            {
                position += direction * remaining;
            }

            return true;
        }
    }
}