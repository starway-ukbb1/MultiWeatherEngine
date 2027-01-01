# MultiWeatherEngine (starway-weather)

Spaceflight Simulator（SFS）天气 mod：17 类天气系统自然生成、演化、移动、合并与消亡。

**当前版本：v2.4.0**

## v2.5 开发预告

下一代天气底层正在开发中，采用全新的模拟与渲染架构，与 v2.4.0 的配置和按键布局不兼容；v2.4.0 仍可继续下载使用。
与 v2.4.0 的逐项对比、开发进度及实机画面见 [v2.5 预告帖](https://github.com/starway-ukbb1/MultiWeatherEngine/issues/1)。

## 功能

- **17 类天气**：台风 / 单体 / 多单体 / 超级单体 / 飑线 / MCS / 沙尘暴 / 温带气旋 / 冬季风暴 / 冰暴 / 浓雾 / 大气河 / 尘卷风 / 火焰风暴 / 德雷科 / 极地涡旋 / 超级风暴。
- **体积云渲染**：7 类 3D raymarch 体积云 + 9 类弱动态侧视贴图，拆成 10 个独立 shader 打包为 `mwe_shaders`；统一 3D 涡柱（龙卷 8 种造型 / 绳状 / 尘卷风）与体积下击暴流。
- **贴行星弧度**：按 SFS 地球半径 315 km、大气 30 km 自适应弯曲，全局现实口径 ×0.3。
- **真实合并与崩溃**：大尺度涡旋走 Fujiwhara 四阶段，对流系统走入流卷吸；真·龙卷螺旋合并与卫星 rope-out 分流；台风分层崩溃（云顶先塌 → 眼墙填塞 → 雨带偏侧 → 低层开槽），对流系统崩溃由阵风锋爆次级单体。
- **气象模拟**：能量制生命周期、海温场与冷尾流、风场 / 降雨 / 降雪 / 冻雨 / 浓雾 / 龙卷 / 下击暴流、风暴雷达与预报。
- **存档与设置**：进存档按行星预生成风暴；官方 Settings → Mods Settings → starway-weather 三页签可调，写回 `typhoon_config.json`。

## 安装

1. 从 Release 下载 `MultiWeatherEngine_v2.4.0_release.zip`，解压出 `MultiWeatherEngine/` 目录。
2. 把 `MultiWeatherEngine.dll` 复制到游戏目录 `Mods/MultiWeatherEngine/` 下（只需这一个 DLL，shader 与贴图已内置）。
3. 启动游戏进入一个世界，按 **F6** 打开气象菜单。

依赖：Harmony（游戏自带）、Unity Mod Loader。**最低游戏版本：1.6**（目标 1.7，PC / Steam）。

## 操作

| 按键 | 功能 |
| --- | --- |
| F6 | 气象指挥中心（召唤 17 类天气 + 附属现象） |
| F7 | 解散选中系统 |
| F8 | 选中系统强度 +1 |
| F9 | 活跃天气系统面板展开 / 收起 |
| Shift+F7 | 隐藏 HUD |
| M | 地图视图叠加风暴轮廓与标签 |

## 从源码编译

需要 .NET SDK，并把 SFS 1.7 依赖 DLL 放到 `lib/`：

```
dotnet build MultiWeatherEngine.csproj -c Release
```

Shader bundle 由 `ShaderBundleProject/`（Unity 6000.1）执行 `BuildShaderBundle.Build` 生成 `mwe_shaders`；`gen_shaders.py` 从 `StormCloud.shader` 生成 `MWECore.cginc` 与 7 个单形态 shader。

## 项目结构

- `MultiWeatherEngine/` — mod 主程序（生命周期、合并、渲染、HUD、设置、API）
- `ShaderBundleProject/Assets/MWEShaders/` — 10 个独立 shader 与 `MWECore.cginc`
- `ShaderBundleProject/Build/mwe_shaders` — 预编译 AssetBundle
- `gen_shaders.py` — shader 拆分生成脚本

## 许可

见 LICENSE。
