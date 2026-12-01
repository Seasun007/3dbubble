using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 全局游戏项目矩阵枚举：新增小游戏项目时只需在此追加枚举项，SDKConfigAsset 面板会自动生成对应配置槽位。
    /// </summary>
    public enum GameType
    {
        [InspectorName("默认测试项目")]
        None = 0,

        [InspectorName("示例小游戏 A")]
        DemoGameA = 1,

        [InspectorName("示例小游戏 B")]
        DemoGameB = 2,
    }
}
