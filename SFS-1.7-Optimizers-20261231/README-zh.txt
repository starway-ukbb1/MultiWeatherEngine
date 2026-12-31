SFS 1.7 Windows 原版优化合集（2026-12-31，12 项完整版）
适配本机 Assembly-CSharp 模块 ea16e52d-cece-4ad9-97e0-eac75219753f（Steam SFS 1.7）。

安装方法：
1. 退出游戏，将本压缩包解压到 Spaceflight Simulator Game 根目录，使包内 Mods 与游戏现有 Mods 合并（不要再多嵌套一层 Mods 文件夹）。
2. 保留各子文件夹与同名 DLL 中的空格；若游戏 Mods 中已有同名旧版 DLL，建议先备份后再覆盖，并用副本存档试飞验证。
3. 每个模组均独立放在各自目录中，不需要其中某项时可直接移出对应文件夹。

包含模组列表（共 12 项）：
- RocketMassCache v1.0.0：火箭质量与重心缓存。
- DistantRocketIdle v1.0.0：未加载火箭的空闲控制与位置快照优化。
- LocalPhysics4B v0.2.2：远距离自由飞行的独立物理场景（实验性功能，Ctrl+F9 切换）。
- Local Physics 4C Diagnostics v0.2.7（本次升级）：近地/分离阶段本地物理帧率诊断与稳定性优化（修复重型火箭分离爬升提前整组交还导致速度偏移中断与卡顿，支持单舰无缝卸载、动态安全高度阈值、单舰视觉释放及 Physics2DFixedUpdate 耗时反馈；实测 440 零件重型火箭物理步均耗 19.62 ms → 1.61 ms，>100 ms 卡顿帧归零；不需要可移走）。
- RcsGuard v0.1.0：原版 RCS 缺失喷焰引用保护，不更换零件或参数。
- StockRcs v0.1.0：原版 RCS 相关行为恢复与兼容优化。
- LandmarkWarmup v0.2.1（本次升级）：地图地标字体预热与文本池优化；新增 ImprovedLandmarks 每帧物体标签查找优化（零分配空跳过、遍历 GameManager.main.rockets 替代全场景 FindObjectsByType<MapRocket>），检测到 SFS Performance Optimizer（E1）时自动让位避免双重补丁冲突；支持 Labels.off 独立开关。
- SFS Input Optimizer v0.1.0：取消选择菜单引用保护与输入统计优化。
- SFS Staging Icon Optimizer v0.1.1：分级图标缓存与跨次重用优化（含内建统计）。
- SFS FuelPipe Optimizer v0.1.2：燃料管路树缓存与热路径分配优化（Ctrl+F11 开关）。
- SFS Flow Optimizer v0.1.0：同帧同源同层级流体扣油合批器（Ctrl+F12 开关），大幅削减多引擎推进帧耗（实测 6.55x–7.94x 合批，误差极微且零报错）。
- AeroExact v1.4.1（本次升级）：火箭局部气动阻力面缓存、MoveModule/SurfaceData 事件失效监听、360° 数学精确凸遮挡剔除（剔除 >90% 内部边）与扁平零 GC 热循环；新增 AeroTrajectory v1.4 地图大气轨迹预测加速（2 槽输入精确缓存、Burst 迎风表面与零反射阻力系数、常数提升积分循环 + 加热早退、1 m RDP 折线抽稀，纯原版无该模组自动跳过；主游戏实测地图轨迹预测耗时 -64%，峰值 79.01 ms → 2.98 ms）；可在 Mods/AeroExact 中新建 Drag.off / Cull.off / Lines.off / Heat.off / Sim.off 单独关闭对应子项。

说明：
- 本合集仅包含上述 12 个原版优化 DLL、本说明文件与 SHA256 校验清单。
- 不包含游戏本体文件、玩家存档、第三方零件/扩展模组、UICtrl-QoL Expansion（独立整合优化版）或 SFS Performance Monitor。
