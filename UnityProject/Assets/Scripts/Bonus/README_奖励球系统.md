# 奖励球系统接入说明

## 一、设计

奖励球**排在球阵最上面**（行 0 一侧，最远离发射口 = 视觉上的「最后面」），统一使用 `Marble_Gold` 材质。

关键行为：**奖励球不参与同色匹配，只当墙壁用。**

| 能力 | 是否支持 | 说明 |
|---|---|---|
| 挡球 / 反弹发射球 | ✅ | 撞到按球面法线反射，飞行继续 |
| 挡住瞄准线 | ✅ | 在 `GridBall` 层，`TrajectoryPredictor` 会命中 |
| 参与同色消除 | ❌ | 颜色索引为 `-1`，BFS 直接跳过 |
| 被异色吸附 | ❌ | 撞到只反弹，不吸附 |
| 掉进篮子 | ❌ | 固定在网格里，不会脱离 |
| 因悬空掉落 | ❌ | 它本身就是天花板，不参与悬空判定 |
| 清空后掉落演出 | ✅ | 普通球清空后统一掉落并结算 |

实现方式：奖励球仍是 `BallView`，但 `ColorType = BonusColorIndex(-1)`。
`ConnectedRegionFinder` 本来就有 `targetColorType < 0` 的提前返回，所以它天然不参与匹配。

## 二、文件

| 文件 | 作用 |
|---|---|
| `BonusBallData.cs` | 奖励球配置（行数、每行列数、分值） |
| `BonusBallManager.cs` | 在球阵顶部插入奖励行；清空后掉落演出；奖励分统计 |
| `BubbleGameFlow.cs` | 一局流程：普通球清空 → 掉落演出 → 结算；触底 / 弹药耗尽判负 |
| `BubbleHud.cs` | 纯代码 HUD（分数/弹药/剩余球）与结算面板，不需要预制体 |

## 三、场景已配置完成

`SampleScene.unity` 里 `Managers` 下已经建好并连好三个物体，**打开场景即可用**：

| 物体 | 组件 | 关键配置 |
|---|---|---|
| `BonusBallManager` | `BonusBallManager` | Bonus Material = `Marble_Gold.mat`；Row Count = 3；Columns Per Row = 0（铺满） |
| `BubbleGameFlow` | `BubbleGameFlow` | 引用 grid / launcher / detachManager / layout / bonusManager 全部已连 |
| `BubbleHud` | `BubbleHud` | 引用 gameFlow / launcher / levelManager 全部已连 |

同时回填了这些引用：

- `BallMatchManager` → `Game Flow`、`Bonus Manager`
- `LevelManager` → `Game Flow`、`Bonus Manager`、`Detach Manager`（原来是空的）

### 想改奖励球数量

选中 `Managers/BonusBallManager`，改 `Settings → Row Count`：

- `3` = 3 行（默认）
- `4` = 4 行
- `0` = 不生成奖励球

`Columns Per Row` 填 `0` 表示铺满整行；填具体数字则居中铺开。

## 四、生成位置说明

球阵行号方向：**第 0 行在顶部（贴天花板），行号越大越靠下、越靠近发射口**。

所以「最后面」= **行 0 那几行**，也就是离玩家最远、最难打到的位置。

`AppendBonusRows()` 在关卡加载完、普通球摆好后调用，通过 `BallGrid.PrependEmptyRows()`：

1. 在行 0 之前插入 N 行空行
2. 已有普通球整体下移 N 行（行号 +N，但世界位置不变）
3. 奖励球填充新的行 `0..N-1`，从中间向两边铺开

> 注意：`BallGrid.AppendEmptyRows()`（末尾追加）仍然保留，但奖励球不再使用它。

## 五、胜负规则

- **胜利**：所有**普通球**清空（奖励球不算），触发掉落演出后结算
- **失败**：普通球压到发射口，或弹药耗尽但还有普通球

判定都刻意排除了奖励球。另外 `BubbleGameFlow` 有 `levelReady` 保护：
必须等球阵里真的有球了才开始判定，避免关卡加载那一帧被误判成「已清空」。

## 六、自测清单

1. 进游戏，球阵**最上方**应有 3 行金色球，材质是 `Marble_Gold`。
2. 把 `Row Count` 改成 4，重进，应变成 4 行。
3. 发射球打到金色球 → 应**反弹**，不会吸附、不会消除。
4. 瞄准线指向金色球 → 瞄准线应在金色球处被挡住。
5. 金色球旁边的普通球被消除后 → 金色球**不应该**掉下来。
6. 把普通球全清空 → 金色球一起掉落，然后弹结算，奖励分计入总分。
7. 重开一局，金色球行数与配置一致。

## 七、已知限制

- 没有关卡推进，重开仍是 `Level_01`。
- 没有死局检测（手牌与剩余球色完全不匹配时不会自动重排）。
- 奖励球是「实心天花板」，普通球无法从上方绕过它，这是设计意图。
