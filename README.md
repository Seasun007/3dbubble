# SimpleFramework

面向**微信小游戏 / 抖音小游戏**的极简、零冗余 Unity 专用开发框架（Unity `2022.3 LTS`）。

## ✨ 核心设计原则

- **脱离重型历史框架**：全新编写极简内核 `SimpleFramework`（零反射启动壁垒、无冗余 FSM 流程、无多语言/配表包袱）。
- **物理防污染程序集（轻量双层隔离）**：仅内核独立为 `SimpleFramework.Runtime` 与 `SimpleFramework.Editor`，外层 `Launcher` 与 `GameScripts` 直接运行于默认 `Assembly-CSharp`，兼顾框架可移植性与业务插件零障碍接入。
- **保留肌肉记忆 API**：统一通过 `GameModule.XXX` 访问核心模块，保留纯 C# `UIWindow / UIWidget` 窗口栈、节点前缀自动生成代码与零 GC `GameEvent` 事件总线。
- **双端小游戏一键切换 & 彻底解耦**：`SDKSwitcher` 物理隔离微信 `WX-WASM-SDK-V2` 与抖音 `ByteGame` SDK 至 `SDK_Storage/`，并排他性同步业务宏与 `YooAsset.MiniGame` 文件系统宏（`UNITY_WEIXIN;WEIXINMINIGAME` / `UNITY_DOUYIN;DOUYINMINIGAME`）。

---

## 📁 目录结构

```text
UnityProject/
├── Packages/
│   ├── UniTask/                      # 异步流基础库
│   └── YooAsset/                     # 资源管理（含 Mini Game 微信/抖音缓存文件系统）
├── SDK_Storage/                      # 双端 SDK 物理隔离仓库（切换平台时自动移入/移出 Assets）
│   ├── WX-WASM-SDK-V2/               # 微信小游戏 SDK
│   └── Plugins/ByteGame/             # 抖音小游戏 SDK
└── Assets/
    ├── AssetArt/                     # 美术原始资源
    ├── AssetRaw/                     # YooAsset 打包资源（Audios / Configs / Effects / Fonts / Scenes / UI / UIRaw）
    ├── Plugins/
    │   └── DnHelper.jslib            # 纯净版 DN SDK WebGL 桥接脚本
    ├── Resources/
    │   ├── FrameworkSettings.asset   # 内核与 YooAsset 运行配置
    │   └── SDKConfigAsset.asset      # 多项目矩阵 SDK 与打点配置
    ├── Scenes/
    │   └── main.unity                # 唯一启动主场景
    ├── SimpleFramework/              # 极简核心框架（可直接整体拷贝复用至任意新工程）
    │   ├── Runtime/                  # Core / Event / Pool / Timer / Save / Network / Resource / Audio / UI / SDK / Analytics
    │   └── Editor/                   # SDKSwitcher / UIScriptGenerator / DnSdkGenerator / EditorQuickMenu / Builder
    ├── Launcher/                     # 首屏轻量 Loading UI 与阶段进度平滑映射
    └── GameScripts/                  # 游戏启动器 (GameEntry) 与业务代码 (GameApp)
```

---

## 🚀 快速开始

1. 用 Unity `2022.3.62f3c1` 打开 `UnityProject`（首次导入会自动生成 `main.unity`、`FrameworkSettings.asset`、`SDKConfigAsset.asset` 与示例预制体；也可手动点击顶部菜单 **`SimpleFramework -> 初始化或修复默认工程配置与主场景`**）。
2. 日常开发保持在 **`SimpleFramework -> SDK 切换 -> 切换到【纯净开发模式】`**，以及 **`SimpleFramework -> 资源运行模式 (Editor) -> 1. 编辑器模拟模式`**。
3. 点击菜单 **`SimpleFramework -> 快捷运行 -> 从启动场景运行 (Ctrl+Shift+P)`** 即可直接进入游戏。
4. 打包资源与发布：
   - 快捷键 **`F8`**（或 **`SimpleFramework -> 资源打包 -> 一键打包当前平台 AB 资源`**）一键构建当前平台 AssetBundle。
   - 快捷键 **`F9`**（或 **`SimpleFramework -> 本地 CDN 服务 -> 打开本地静态文件服务面板`**）零依赖一键启动支持本机与局域网真机访问的静态文件服务器（自动映射 YooAsset `Bundles/` 与微信 `/wxwebgl` 首包目录）。
   - 打开 **`SimpleFramework -> 资源打包 -> 打开一键资源打包与出包面板`**，可一键切换【小游戏远端 CDN 预设】/【APK & iOS 单机整包预设】/【APK & iOS 热更首包预设】，并支持 **打包 AB + 同步 CDN 配置 + 导出微信小游戏 / 构建 APK** 全自动流水线。

---

## 🧩 常用 API 速查

```csharp
// 1. 打开与关闭纯 C# UI 窗口
await GameModule.UI.ShowUIAsyncAwait<DemoMainUI>();
GameModule.UI.CloseUI<DemoMainUI>();

// 2. 异步加载资源 / 实例化预制体（销毁实例时自动释放 AssetHandle）
var sprite = await GameModule.Resource.LoadAssetAsync<Sprite>("icon_coin");
var actorGo = await GameModule.Resource.LoadGameObjectAsync("HeroActor", parentTransform);

// 3. 零 GC 事件监听与派发（UI 内请优先使用 AddUIEvent 自动解绑）
GameEvent.Send("Player.GoldChanged", 100);
GameEvent.Publish(new SDKSceneLaunchEvent { LaunchType = ESceneLaunchType.Sidebar });

// 4. 音频与本地存档（自动兼容抖音 TT.PlayerPrefs 与标准 PlayerPrefs）
GameModule.Audio.PlayMusic("bgm_main");
GameModule.Audio.PlayUISound("ui_click");
GameModule.Save.SetObject("PlayerSave", mySaveData);
var save = GameModule.Save.GetObject<MySaveData>("PlayerSave");

// 5. 小游戏双端 SDK 与买量打点
GameModule.SDK.ShowVideoAdSafe(success => { if (success) GrantReward(); });
GameModule.Analytics.LogLevelStart(1);
GameModule.Analytics.LogLevelSuccess(1, durationSeconds: 18.5f, adCount: 0);

// 6. 轻量 HTTP 请求、服务器时间校准与网络头像缓存（内置 LRU 释放与列表复用防串图）
GameModule.Http.SetAvatar(imgAvatar, avatarUrl, defaultAvatarSprite);
var resp = await GameModule.Http.PostJsonAsync<LoginReq, LoginResp>("https://api.xxx.com/login", req);
long serverTime = GameModule.Http.ServerUnixTimeSeconds;
```
