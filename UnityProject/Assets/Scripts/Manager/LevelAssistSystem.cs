using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 卡点关防流失“暗保护”（DDA 动态难度调节系统）。
    ///
    /// 工作机制（对玩家完全无感，不弹窗打扰）：
    ///   - 记录玩家在当前关卡的连续失败次数（PlayerPrefs 持久化，通关后自动清零）；
    ///   - 连续失败 0~1 次：正常难度；
    ///   - 连续失败 2 次：暗中额外 +3 发弹药，并适度提高前排大色块同色球的抽中权重（幂次 1.35）；
    ///   - 连续失败 3 次：暗中额外 +5 发弹药，显著提高前排大色块同色球权重（幂次 1.80）；
    ///   - 连续失败 >= 4 次：暗中额外 +8 发弹药，强力倾斜前排大色块同色球权重（幂次 2.40），防止玩家被死卡流失。
    /// </summary>
    public static class LevelAssistSystem
    {
        private const string PrefsLevelKey = "HexBubble_DDA_FailLevel";
        private const string PrefsFailCountKey = "HexBubble_DDA_FailCount";

        /// <summary>获取指定关卡当前的连续失败次数。</summary>
        public static int GetConsecutiveFailures(int levelNumber)
        {
            int safeLevel = Mathf.Max(1, levelNumber);
            if (PlayerPrefs.GetInt(PrefsLevelKey, -1) != safeLevel)
                return 0;

            return Mathf.Max(0, PlayerPrefs.GetInt(PrefsFailCountKey, 0));
        }

        /// <summary>本关失败时调用，累加连败计数。</summary>
        public static void RecordFailure(int levelNumber)
        {
            int safeLevel = Mathf.Max(1, levelNumber);
            int cur = GetConsecutiveFailures(safeLevel);
            int next = cur + 1;

            PlayerPrefs.SetInt(PrefsLevelKey, safeLevel);
            PlayerPrefs.SetInt(PrefsFailCountKey, next);
            PlayerPrefs.Save();

            Debug.Log($"[LevelAssistSystem] 第{safeLevel}关连续失败 {next} 次（下一局暗保护：+{GetExtraBonusShots(safeLevel)}发，权重幂次={GetDominantColorExponent(safeLevel):F2}）");
        }

        /// <summary>本关通关时调用，立即清零连败计数。</summary>
        public static void RecordVictory(int levelNumber)
        {
            int safeLevel = Mathf.Max(1, levelNumber);
            if (PlayerPrefs.GetInt(PrefsLevelKey, -1) == safeLevel)
            {
                PlayerPrefs.SetInt(PrefsFailCountKey, 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>根据连败次数返回本局暗中额外赠送的发射球数。</summary>
        public static int GetExtraBonusShots(int levelNumber)
        {
            int fails = GetConsecutiveFailures(levelNumber);
            if (fails >= 4) return 8;
            if (fails == 3) return 5;
            if (fails == 2) return 3;
            return 0;
        }

        /// <summary>
        /// 根据连败次数返回前排优势颜色权重幂次（1.0 = 正常线性权重；> 1.0 时越容易发到眼前大色块对应的颜色）。
        /// </summary>
        public static float GetDominantColorExponent(int levelNumber)
        {
            int fails = GetConsecutiveFailures(levelNumber);
            if (fails >= 4) return 2.40f;
            if (fails == 3) return 1.80f;
            if (fails == 2) return 1.35f;
            return 1.0f;
        }
    }
}
