using System;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 单个奖励球的运行时数据。
    /// 目前只有一种奖励球（金色 Marble_Gold），保留类型字段是为了后续扩展。
    /// </summary>
    [Serializable]
    public struct BonusBallData
    {
        /// <summary>分值，结算时按收集数量累加。</summary>
        public int Score;

        public BonusBallData(int score)
        {
            Score = score;
        }
    }

    /// <summary>
    /// 奖励球配置。
    ///
    /// 生成方式：在球阵「最上面」（行 0 一侧，最远离发射口 = 视觉上的最后面）
    /// 插入 N 行奖励球，已有球整体下移，数量完全由 Inspector 控制。
    ///
    /// 奖励球与普通球的区别：
    /// 1. 使用 Marble_Gold 材质，视觉上可区分。
    /// 2. 颜色索引为 -1，不参与同色匹配，只当墙壁。
    /// 3. 可以挡球、反弹、挡住瞄准线；但不会被消除，也不会掉进篮子。
    /// 4. 普通球清空后，残留的奖励球一起掉落并计入奖励分。
    /// </summary>
    [Serializable]
    public class BonusBallSettings
    {
        [Header("球阵顶部插入的奖励行")]
        [Tooltip("在球阵最上面插入几行奖励球。0 表示不加。")]
        [Range(0, 8)]
        public int rowCount = 3;

        [Tooltip("每行填充的列数。填 0 表示铺满整行（等于球阵列数）。")]
        [Range(0, 40)]
        public int columnsPerRow = 0;

        [Tooltip("每行是否从左右随机收边，让奖励行看起来不那么死板")]
        public bool randomizeEdges = false;

        [Header("奖励球分值")]
        [Tooltip("每消除一个奖励球获得的分值")]
        [Min(0)]
        public int scorePerBall = 150;

        public BonusBallData Build()
        {
            return new BonusBallData(scorePerBall);
        }

        /// <summary>
        /// 计算某一行实际要放几个奖励球。
        /// </summary>
        public int GetRowWidth(int gridColumnCount)
        {
            int width = columnsPerRow > 0
                ? Mathf.Min(columnsPerRow, gridColumnCount)
                : gridColumnCount;

            if (!randomizeEdges || width <= 2)
                return Mathf.Max(0, width);

            // 左右各随机收掉 0~2 个，但至少保留一半宽度
            int trimLeft = UnityEngine.Random.Range(0, 3);
            int trimRight = UnityEngine.Random.Range(0, 3);

            int result = width - trimLeft - trimRight;

            return Mathf.Max(Mathf.CeilToInt(width * 0.5f), result);
        }
    }
}
