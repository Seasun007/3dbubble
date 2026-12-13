using System;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 全局体力系统（纯逻辑与持久化层，不依赖具体 UI 或场景物体）。
    ///
    /// 职责：
    ///   1. 管理当前体力值、上限、单局消耗量与恢复间隔（默认上限 5，每 120 秒恢复 1 点）；
    ///   2. 使用 UTC 时间戳持久化到 PlayerPrefs，离线关闭游戏后再打开也能精确补回体力；
    ///   3. 提供 TryConsume / AddStamina / Tick 等统一接口，并通过事件通知所有 UI 刷新。
    /// </summary>
    public static class StaminaSystem
    {
        public const int DefaultMaxStamina = 10;
        public const int DefaultRecoverIntervalSeconds = 300;
        public const int DefaultCostPerGame = 1;

        private const string PrefsStaminaKey = "HexBubble_Stamina_Current";
        private const string PrefsLastTickUtcKey = "HexBubble_Stamina_LastTickUtc";

        private static bool initialized;
        private static int currentStamina = DefaultMaxStamina;
        private static long lastRecoverUtcSeconds;

        /// <summary>体力上限。</summary>
        public static int MaxStamina { get; set; } = DefaultMaxStamina;

        /// <summary>每回复 1 点体力所需秒数（默认 120 秒 = 02:00）。</summary>
        public static int RecoverIntervalSeconds { get; set; } = DefaultRecoverIntervalSeconds;

        /// <summary>单局挑战默认消耗体力。</summary>
        public static int CostPerGame { get; set; } = DefaultCostPerGame;

        /// <summary>当前体力变化时触发：(当前体力, 上限)。</summary>
        public static event Action<int, int> StaminaChanged;

        /// <summary>体力成功消耗时触发：(消耗数量, 剩余体力)。</summary>
        public static event Action<int, int> StaminaConsumed;

        /// <summary>体力不足导致消耗失败时触发：(需要数量, 当前体力)。</summary>
        public static event Action<int, int> StaminaInsufficient;

        /// <summary>体力恢复或补充时触发：(增加数量, 当前体力)。</summary>
        public static event Action<int, int> StaminaRecovered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeCache()
        {
            initialized = false;
            StaminaChanged = null;
            StaminaConsumed = null;
            StaminaInsufficient = null;
            StaminaRecovered = null;
        }

        /// <summary>当前可用体力（读取前自动结算经过的恢复时间）。</summary>
        public static int CurrentStamina
        {
            get
            {
                EnsureInitialized();
                SettleElapsedRecovery(notify: false);
                return currentStamina;
            }
        }

        /// <summary>体力是否已满。</summary>
        public static bool IsFull => CurrentStamina >= MaxStamina;

        /// <summary>是否有足够体力开始一局。</summary>
        public static bool HasEnough(int amount = DefaultCostPerGame)
        {
            return CurrentStamina >= Mathf.Max(0, amount);
        }

        /// <summary>距离下一次自动恢复还剩多少秒（满体力返回 0）。</summary>
        public static int SecondsToNextRecover
        {
            get
            {
                EnsureInitialized();
                SettleElapsedRecovery(notify: false);

                if (currentStamina >= MaxStamina || RecoverIntervalSeconds <= 0)
                    return 0;

                long now = GetUtcNowSeconds();
                long elapsed = Math.Max(0L, now - lastRecoverUtcSeconds);
                int remain = RecoverIntervalSeconds - (int)(elapsed % RecoverIntervalSeconds);
                return Mathf.Clamp(remain, 0, RecoverIntervalSeconds);
            }
        }

        /// <summary>供 UI 轮询调用（如每秒一次），倒计时归零自动回复并通知界面刷新。</summary>
        public static void Tick()
        {
            EnsureInitialized();
            SettleElapsedRecovery(notify: true);
        }

        /// <summary>
        /// 尝试消耗指定体力。
        /// 足够则扣除、持久化并返回 true；不足则触发 StaminaInsufficient 并返回 false。
        /// </summary>
        public static bool TryConsume(int amount = DefaultCostPerGame)
        {
            EnsureInitialized();
            SettleElapsedRecovery(notify: true);

            int cost = Mathf.Max(1, amount);
            if (currentStamina < cost)
            {
                StaminaInsufficient?.Invoke(cost, currentStamina);
                return false;
            }

            bool wasFull = currentStamina >= MaxStamina;
            currentStamina -= cost;

            // 从满体力变成未满时，立刻从当前时刻开始计算回复倒计时
            if (wasFull && currentStamina < MaxStamina)
            {
                lastRecoverUtcSeconds = GetUtcNowSeconds();
            }

            SaveToPrefs();
            StaminaConsumed?.Invoke(cost, currentStamina);
            StaminaChanged?.Invoke(currentStamina, MaxStamina);
            return true;
        }

        /// <summary>
        /// 增加/补充体力（点击 + 按钮、签到奖励、激励广告等入口均可直接调用）。
        /// 返回实际增加的点数。
        /// </summary>
        public static int AddStamina(int amount, bool allowExceedMax = false)
        {
            EnsureInitialized();
            SettleElapsedRecovery(notify: false);

            if (amount <= 0)
                return 0;

            int before = currentStamina;
            currentStamina = allowExceedMax
                ? currentStamina + amount
                : Mathf.Min(MaxStamina, currentStamina + amount);

            int gained = currentStamina - before;
            if (gained <= 0)
                return 0;

            if (currentStamina >= MaxStamina)
                lastRecoverUtcSeconds = 0;

            SaveToPrefs();
            StaminaRecovered?.Invoke(gained, currentStamina);
            StaminaChanged?.Invoke(currentStamina, MaxStamina);
            return gained;
        }

        /// <summary>一键回满体力（调试或道具使用）。</summary>
        public static void RefillFull()
        {
            EnsureInitialized();
            int missing = Mathf.Max(0, MaxStamina - currentStamina);
            if (missing > 0)
                AddStamina(missing);
        }

        /// <summary>格式化状态文案：满体力显示「5/5」，未满显示倒计时「01:45」。</summary>
        public static string FormatStatusText()
        {
            if (IsFull)
                return $"{CurrentStamina}/{MaxStamina}";

            int sec = SecondsToNextRecover;
            int min = sec / 60;
            int rem = sec % 60;
            return $"{min:D2}:{rem:D2}";
        }

        private static void EnsureInitialized()
        {
            if (initialized)
                return;

            initialized = true;

            if (PlayerPrefs.HasKey(PrefsStaminaKey))
            {
                currentStamina = Mathf.Max(0, PlayerPrefs.GetInt(PrefsStaminaKey, MaxStamina));
                string rawUtc = PlayerPrefs.GetString(PrefsLastTickUtcKey, "0");
                if (!long.TryParse(rawUtc, out lastRecoverUtcSeconds))
                    lastRecoverUtcSeconds = 0;
            }
            else
            {
                currentStamina = MaxStamina;
                lastRecoverUtcSeconds = 0;
                SaveToPrefs();
            }

            if (currentStamina < MaxStamina && lastRecoverUtcSeconds <= 0)
            {
                lastRecoverUtcSeconds = GetUtcNowSeconds();
                SaveToPrefs();
            }

            SettleElapsedRecovery(notify: false);
        }

        private static void SettleElapsedRecovery(bool notify)
        {
            if (currentStamina >= MaxStamina || RecoverIntervalSeconds <= 0)
            {
                if (lastRecoverUtcSeconds != 0)
                {
                    lastRecoverUtcSeconds = 0;
                    SaveToPrefs();
                }
                return;
            }

            long now = GetUtcNowSeconds();
            if (lastRecoverUtcSeconds <= 0 || lastRecoverUtcSeconds > now)
            {
                lastRecoverUtcSeconds = now;
                SaveToPrefs();
                return;
            }

            long elapsed = now - lastRecoverUtcSeconds;
            if (elapsed < RecoverIntervalSeconds)
                return;

            int recovered = (int)(elapsed / RecoverIntervalSeconds);
            if (recovered <= 0)
                return;

            int before = currentStamina;
            currentStamina = Mathf.Min(MaxStamina, currentStamina + recovered);
            int actualGained = currentStamina - before;

            if (currentStamina >= MaxStamina)
                lastRecoverUtcSeconds = 0;
            else
                lastRecoverUtcSeconds += (long)recovered * RecoverIntervalSeconds;

            SaveToPrefs();

            if (notify && actualGained > 0)
            {
                StaminaRecovered?.Invoke(actualGained, currentStamina);
                StaminaChanged?.Invoke(currentStamina, MaxStamina);
            }
        }

        private static long GetUtcNowSeconds()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        private static void SaveToPrefs()
        {
            PlayerPrefs.SetInt(PrefsStaminaKey, currentStamina);
            PlayerPrefs.SetString(PrefsLastTickUtcKey, lastRecoverUtcSeconds.ToString());
            PlayerPrefs.Save();
        }
    }
}
