using System;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 多项目矩阵 SDK 配置文件（OnValidate 自动同步 GameType 枚举槽位，永不丢失已填参数）。
    /// </summary>
    [CreateAssetMenu(fileName = "SDKConfigAsset", menuName = "SimpleFramework/SDKConfigAsset")]
    public class SDKConfig : ScriptableObject
    {
        [Header("当前打包运行的目标游戏类型")]
        public GameType CurrentGameType = GameType.None;

        [Header("=== 各游戏多平台参数矩阵 ===")]
        [Tooltip("修改 GameType 枚举后自动生成对应槽位，无需手动增删数组长度")]
        public GamePlatformConfig[] AllGameConfigs = Array.Empty<GamePlatformConfig>();

        public PlatformItem GetCurrentPlatformConfig() => GetCurrentPlatformConfig(CurrentGameType);

        public PlatformItem GetCurrentPlatformConfig(GameType targetGameType)
        {
            if (AllGameConfigs == null || AllGameConfigs.Length == 0)
            {
                return new PlatformItem();
            }

            var group = Array.Find(AllGameConfigs, x => x != null && x.GameType == targetGameType);
            if (group == null)
            {
                Log.Warning($"[SDKConfig] 未找到 {targetGameType} 的配置组，返回空默认项。");
                return new PlatformItem();
            }

#if UNITY_WEIXIN && !UNITY_EDITOR
            return group.WechatConfig ?? new PlatformItem();
#elif UNITY_DOUYIN && !UNITY_EDITOR
            return group.DouyinConfig ?? new PlatformItem();
#else
            return group.EditorConfig ?? group.WechatConfig ?? new PlatformItem();
#endif
        }

        public GamePlatformConfig GetGameGroup(GameType targetGameType)
        {
            if (AllGameConfigs == null) return null;
            return Array.Find(AllGameConfigs, x => x != null && x.GameType == targetGameType);
        }

        private void OnValidate()
        {
            SyncWithEnum();
        }

        public void SyncWithEnum()
        {
            GameType[] enumValues = (GameType[])Enum.GetValues(typeof(GameType));
            int count = enumValues.Length;

            if (AllGameConfigs == null || AllGameConfigs.Length != count)
            {
                var next = new GamePlatformConfig[count];
                for (int i = 0; i < count; i++)
                {
                    GameType t = enumValues[i];
                    GamePlatformConfig existing = AllGameConfigs != null
                        ? Array.Find(AllGameConfigs, x => x != null && x.GameType == t)
                        : null;

                    next[i] = existing ?? new GamePlatformConfig { GameType = t };
                    next[i].GameType = t;
                    next[i].InspectorTitle = $"[{t}] 专属配置";
                }
                AllGameConfigs = next;
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    if (AllGameConfigs[i] != null)
                    {
                        AllGameConfigs[i].InspectorTitle = $"[{AllGameConfigs[i].GameType}] 专属配置";
                    }
                }
            }
        }
    }
}
