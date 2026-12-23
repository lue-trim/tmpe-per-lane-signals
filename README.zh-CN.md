# TM:PE 分车道红绿灯同步（TM:PE Per-Lane Signals）

**让道路资产自带的红绿灯摆件跟随 [TM:PE](https://steamcommunity.com/sharedfiles/filedetails/?id=1637663252) 的分向相位（左转 / 直行 / 右转）逐车道显示——不需要 Procedural Objects，不需要 IMT 手动摆放绑定，也不用输入路口编号。**

![cover](images/cover_1280x720.png)

English README: [README.md](README.md)

## 解决的问题

原版 CS1 里，一个路段端只有一个视觉红绿灯状态（`NetSegment.m_trafficLightState0/1` 每段端 2 bit）。
TM:PE 的定时/手动红绿灯内部虽然按 `LightLeft / LightMain / LightRight` 分向存储，但写回游戏视觉时
`CustomSegmentLight.GetVisualLightState()` 会把三向压平：任一方向绿 → 整个绿、全红 → 红、否则黄。
于是「圆饼灯」模式天然同步，一旦设置成分开的箭头灯，游戏里就会「一处绿全绿」。

通行逻辑本身一直是对的，问题只在视觉。已知的替代方案（把红绿灯转成 PO 再逐灯绑定相位，如
*Real Signals*）需要先隐藏道路自带摆件、手动摆位、输入节点 ID、再逐相位配颜色，比较繁琐。

## 本 mod 做什么

`TM:PE Per-Lane Signals` 补丁在 `NetLane.RenderInstance` 上：只改道路自带红绿灯摆件
（`NetLaneProps.Prop`，`m_colorMode = StartState/EndState`）渲染时传入的颜色参数，把原来
「整段端一个颜色」换成「该车道自己的 TM:PE 分向灯态」按原版 `GetTrafficLightNodeState`
算法算出的颜色（含黄灯过渡和行人 b 通道）。

效果：每条车道各自带灯头的道路（比如 RoadBuilder 道路）上，每个灯头各显各的方向状态——左转车道
的灯在 TMPE 左转相位绿时显示绿、红时显示红，直行/右转车道互不影响；行人道的行人灯摆件跟随行人灯态。
全程自动，照常在 TMPE 里设定时红绿灯即可，没有任何额外面板/绑定/逐路口设置。mod 只改渲染时的临时
颜色参数，**不写任何游戏数据**，TM:PE 的通行逻辑完全不受影响。

## 行为细节

- **方向识别**：按车道最终箭头（`Left` / `Forward` / `Right`，含 TM:PE 自定义车道箭头）判断；
  组合箭头按 直行 → 左转 → 右转 取第一个非红状态。
- **非行驶车道（Curb/人行道上的摆件）**：RoadBuilder 等资产也会把灯头挂在 Curb 车道。它们跟随
  同朝端最近的「有信号的」车道：普通车道、公交专用道、有轨电车轨道都算候选，距离相同时优先级为
  有轨电车 > 公交 > 普通车道；所以挨着电车轨道的灯头会显示电车轨道自己的 TM:PE 灯态。左右箭头车道
  互换位置也能正确识别（按每个路口端就近找车道）。
- **混合导向车道**：一条车道同时有「直行+左转」等两个方向时只能对应一个灯态，灯头会回落到
  TM:PE 的合并规则。使用分向红绿灯时建议给每条车道单独设置单一导向箭头。
- **单一共享灯头 / 普通道路**：如果这个路口端没有可对应的分向车道，则回落到 TM:PE 默认的压平
  规则（与原版/TM:PE 表现一致），所以没有分车道灯头的普通道路视觉不变。
- **模式**：TMPE 定时红绿灯和手动红绿灯都生效；没有在跑 TMPE 模拟（或 `timedLightsEnabled`
  关闭）时完全不动原版颜色。
- **适用任何道路资产**（不限于 RoadBuilder）：灯是普通 lane prop 的资产都能用，单灯头资产会走回落。

### 限制

一个摆件只有一个 `_Color`（r/g/b 已分别给红黄过渡 / 绿 / 行人），所以**单个灯头内部不能同时显示三支
不同颜色的箭头**。要让不同方向各显各的，需要资产为每条车道提供独立灯头（RoadBuilder 和多数现代道路
资产都满足）；只有单个共享灯头的路口端按压平规则显示。

## 依赖

- 《城市：天际线》CS1（Steam 最新版）
- [TM:PE 11.9.4.1 STABLE](https://steamcommunity.com/sharedfiles/filedetails/?id=1637663252)
  （通过反射读取其内部状态，不需要编译期引用；其他 11.x 版本大概率可用）
- [CitiesHarmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402) 2.0.x

不依赖任何道路资产、摆件包或路口 mod。交通灯摆件本身（如 Clus *Traffic Lights*）**不包含**在本 mod 中。

## 安装

1. 创意工坊订阅（或下载 release 里的 DLL 放到本地 mod 目录）。
2. 在 内容管理器 → 模组 中启用 **TMPE Per-Lane Signals**（本地 mod 需手动启用；用 Skyve 的话在
   playset 里启用）。游戏内显示名特意写成不带冒号的 `TMPE`：TM:PE 的兼容性检查会把任何名字含
   `TM:PE`（带冒号）的模组误判成"重复安装的 TM:PE"。
3. 进城市即可，无需额外设置。

用 Skyve playset 管理内容的注意：确保道路资产用到的摆件包（例如 Clus Traffic Lights 2032407437）
也在当前 playset 里，否则游戏本身加载资产时就会报 `Unknown prefab: <id>.<name>`，灯摆件根本不存在。

## 实现原理（技术）

- Harmony 前缀 `NetLane.RenderInstance(ushort segmentID, uint laneID, NetInfo.Lane laneInfo,
  ref Color startColor, ref Color endColor, bool invert)`。
- 对带非 `Default` 颜色模式摆件的车道：判断该车道朝哪个路段端 → 找负责车道（本车道，或同朝端
  最近的有信号车道，普通道/公交专用道/有轨电车轨道均计入，同距离按 电车 > 公交 > 普通）→ 按负责
  车道的车道索引调用 TM:PE 的 `GetCustomLight(laneIndex)`（它会按该车道的车辆类型返回普通/公交/
  电车对应的 `CustomSegmentLight`，无独立灯时回落主灯），读 `LightLeft / LightMain / LightRight`
  与 `PedestrianLightState` → 按 `RoadBaseAI.GetTrafficLightNodeState` 同款算法算出颜色并覆写
  颜色槽。`Both` 方向车道（如共用中间电车轨道）视为朝向路口两端。
- 对 TM:PE 全部使用缓存反射，不编译期引用 `TrafficManager.dll`；找不到类型/成员时静默不生效，只写一
  行日志到 `Cities_Data/TMPEPerLaneSignals.log`。
- 性能：灯态按路段端每 2 帧采样一次，是否在跑模拟按节点每 20 帧查一次；热路径只处理带颜色模式摆件的
  车道。

## 构建

需要 .NET SDK（Roslyn `csc.dll`）、游戏的 `Cities_Data/Managed` 程序集、`CitiesHarmony.Harmony.dll`
（net35，CitiesHarmony 2.0.4）：

```bash
MANAGED="/path/to/Cities_Skylines/Cities_Data/Managed" \
CHARMONY="/path/to/CitiesHarmony.Harmony.2.0.4/lib/net35/CitiesHarmony.Harmony.dll" \
./build.sh
```

产物：`dist/TMPEPerLaneSignals.dll`。

## 已测试

- TM:PE 11.9.4.1 STABLE + RoadBuilder (BlankRoadBuilder) 道路 + Clus *Traffic Lights* 摆件包，
  资产工具内实测（进城市场景尚待玩家实机确认）。
- 验证过的情形：丁字路口三向分向相位；十字路口「左转圆饼+右转箭头」与「左转箭头+右转圆饼」两种组合；
  三向箭头灯（右侧灯头按右转+直行合并显示）；左右箭头车道互换位置（右转放左边）；用 BOB 把左侧人行道
  灯换成普通信号灯（自动跟随同向最左侧车道）；普通非 RoadBuilder 道路回落到 TMPE 默认合并规则。

## 致谢

- TM:PE（Traffic Manager: President Edition）团队与 CS 模组社区——灯态数据来源；本 mod 只读取其状态。
- 本 mod 不包含任何游戏、TM:PE 或摆件包资源。

## 许可

[MIT](LICENSE) © 2026 lue-trim（卤鹅菌）
