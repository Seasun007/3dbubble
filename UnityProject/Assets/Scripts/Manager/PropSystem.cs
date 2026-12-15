using System;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 局内三种强化道具类型。
    /// </summary>
    public enum PropType
    {
        None = 0,
        /// <summary>彩虹球：按时间间隔自动切换主发射球颜色，玩家看准时机发射锁定当前色。</summary>
        Rainbow = 1,
        /// <summary>追踪球：强化主发射球，无视发射角度与异色阻挡，自动追踪命中最近的同色区域。</summary>
        Homing = 2,
        /// <summary>染色球：命中同色球无效并返还道具次数；命中异色球则把球阵中的球染成发射球颜色。</summary>
        Dye = 3,
    }

    /// <summary>
    /// 染色球命中异色球时的染色范围（可在 BallMatchManager Inspector 中自由切换）。
    /// </summary>
    public enum DyeTargetScope
    {
        /// <summary>只把被撞异色球所在的连通同色区域染成发射球颜色并掉落。</summary>
        HitConnectedRegion = 0,
        /// <summary>把球阵中所有与被撞异色球同色的球都染成发射球颜色。</summary>
        AllOfHitColorInGrid = 1,
        /// <summary>把整个球阵中的所有普通球全部染成发射球颜色。</summary>
        EntireGrid = 2,
    }

    /// <summary>
    /// 全局道具数据与激励广告接入层（纯静态逻辑 + PlayerPrefs 持久化）。
    ///
    /// 职责：
    ///   1. 管理三种道具的持有数量与持久化（默认初始各送 1 个方便体验，可在下方修改）；
    ///   2. 提供 TryConsume / AddCount / RequestRewardAdForProp 统一接口；
    ///   3. 预留 RewardAdHandler 委托，正式上线接微信/抖音/聚合广告 SDK 时只需赋一次回调。
    /// </summary>
    public static class PropSystem
    {
        public const int DefaultInitialCount = 0;

        private const string PrefsPrefix = "HexBubble_Prop_Count_";
        private const string PrefsUnlockPrefix = "HexBubble_Prop_Unlocked_";

        private static bool initialized;
        private static readonly int[] counts = new int[4];

        /// <summary>
        /// 激励视频广告回调钩子：参数为 (请求的道具类型, 广告播放完成回调 onResult(是否发放奖励))。
        /// 留空时默认视为本地调试模式，点击弹窗确认后直接发放 +1。
        /// </summary>
        public static Action<PropType, Action<bool>> RewardAdHandler;

        /// <summary>任意道具数量变化时触发：(道具类型, 最新数量)。</summary>
        public static event Action<PropType, int> PropCountChanged;

        /// <summary>道具触发返还时触发：(道具类型, 提示文案)。</summary>
        public static event Action<PropType, string> PropRefunded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeCache()
        {
            initialized = false;
            PropCountChanged = null;
            PropRefunded = null;
        }

        public static string GetDisplayName(PropType type)
        {
            switch (type)
            {
                case PropType.Rainbow: return "彩虹球";
                case PropType.Homing:  return "追踪球";
                case PropType.Dye:     return "染色球";
                default:               return string.Empty;
            }
        }

        public static string GetShortDescription(PropType type)
        {
            switch (type)
            {
                case PropType.Rainbow: return "主球定时变色，看准时机发射";
                case PropType.Homing:  return "无视角度与异色，自动追踪同色区";
                case PropType.Dye:     return "撞异色染成主球色，撞同色返还";
                default:               return string.Empty;
            }
        }

        public static int GetUnlockLevel(PropType type)
        {
            switch (type)
            {
                case PropType.Rainbow: return 2;
                case PropType.Homing:  return 3;
                case PropType.Dye:     return 4;
                default:               return 1;
            }
        }

        /// <summary>
        /// 判断道具是否已解锁：仅当已有永久解锁记录、或当前关卡已达到该道具的解锁关卡时才解锁。
        /// 在未解锁前通过签到/分享/小程序等提前领取的数量会安全保留，到达对应关卡解锁后自动可用。
        /// </summary>
        public static bool IsUnlocked(PropType type)
        {
            int idx = ToIndex(type);
            if (idx <= 0)
                return false;

            if (PlayerPrefs.GetInt(PrefsUnlockPrefix + idx, 0) == 1)
                return true;

            if (LevelManager.GetActiveLevelNumber() >= GetUnlockLevel(type))
            {
                PlayerPrefs.SetInt(PrefsUnlockPrefix + idx, 1);
                PlayerPrefs.Save();
                return true;
            }

            return false;
        }

        /// <summary>永久解锁指定道具并通知 UI 刷新。</summary>
        public static void Unlock(PropType type)
        {
            int idx = ToIndex(type);
            if (idx <= 0)
                return;

            EnsureInitialized();
            PlayerPrefs.SetInt(PrefsUnlockPrefix + idx, 1);
            PlayerPrefs.Save();
            PropCountChanged?.Invoke(type, counts[idx]);
        }

        public static int GetCount(PropType type)
        {
            int idx = ToIndex(type);
            if (idx <= 0)
                return 0;

            EnsureInitialized();
            return counts[idx];
        }

        public static bool TryConsume(PropType type, int amount = 1)
        {
            int idx = ToIndex(type);
            if (idx <= 0)
                return false;

            EnsureInitialized();
            int cost = Mathf.Max(1, amount);
            if (counts[idx] < cost)
                return false;

            counts[idx] -= cost;
            SaveProp(type, counts[idx]);
            PropCountChanged?.Invoke(type, counts[idx]);
            return true;
        }

        public static void AddCount(PropType type, int amount = 1)
        {
            int idx = ToIndex(type);
            if (idx <= 0 || amount <= 0)
                return;

            EnsureInitialized();
            counts[idx] += amount;
            SaveProp(type, counts[idx]);
            PropCountChanged?.Invoke(type, counts[idx]);
        }

        /// <summary>
        /// 返还 1 次道具并广播提示文案（例如染色球命中同色球、或场上无同色球时）。
        /// </summary>
        public static void RefundOne(PropType type, string reason)
        {
            if (ToIndex(type) <= 0)
                return;

            AddCount(type, 1);
            PropRefunded?.Invoke(type, reason);
        }

        /// <summary>
        /// 仅广播一条道具提示文案（不改动持有数量）。
        /// </summary>
        public static void NotifyMessage(PropType type, string reason)
        {
            PropRefunded?.Invoke(type, reason);
        }

        /// <summary>
        /// 请求通过观看激励广告获得 +1 个指定道具。
        /// </summary>
        public static void RequestRewardAdForProp(PropType type, Action<bool> onCompleted = null)
        {
            if (ToIndex(type) <= 0)
            {
                onCompleted?.Invoke(false);
                return;
            }

            if (RewardAdHandler != null)
            {
                RewardAdHandler.Invoke(type, rewarded =>
                {
                    if (rewarded)
                        AddCount(type, 1);

                    onCompleted?.Invoke(rewarded);
                });
                return;
            }

            // 未接入外部广告 SDK 时：本地演示默认发放 +1
            AddCount(type, 1);
            onCompleted?.Invoke(true);
        }

        private static void EnsureInitialized()
        {
            if (initialized)
                return;

            initialized = true;
            LoadProp(PropType.Rainbow);
            LoadProp(PropType.Homing);
            LoadProp(PropType.Dye);
        }

        private static void LoadProp(PropType type)
        {
            int idx = ToIndex(type);
            string key = PrefsPrefix + idx;
            if (PlayerPrefs.HasKey(key))
            {
                counts[idx] = Mathf.Max(0, PlayerPrefs.GetInt(key, DefaultInitialCount));
            }
            else
            {
                counts[idx] = Mathf.Max(0, DefaultInitialCount);
                PlayerPrefs.SetInt(key, counts[idx]);
            }
        }

        private static void SaveProp(PropType type, int value)
        {
            int idx = ToIndex(type);
            PlayerPrefs.SetInt(PrefsPrefix + idx, Mathf.Max(0, value));
            PlayerPrefs.Save();
        }

        private static int ToIndex(PropType type)
        {
            int idx = (int)type;
            return idx >= 1 && idx <= 3 ? idx : 0;
        }
    }
}
