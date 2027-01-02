# MultiWeatherEngine v2.5

Spaceflight Simulator 1.6 / 1.7 · Windows · 作者 starway

[下载安装包](https://github.com/starway-ukbb1/MultiWeatherEngine/releases/download/v2.5/MultiWeatherEngine_v2.5_release.zip) · [发布记录](https://github.com/starway-ukbb1/MultiWeatherEngine/releases) · [使用与构建说明](Engine/README.md)

兼容性说明：1.7 已进行实机测试。1.6 按相同代码结构声明兼容，尚未进行独立实机验证。

MultiWeatherEngine 模拟沿行星表面移动的天气系统。云层、风场与降水跟随当地天气变化，风会作用于当前火箭和物理模拟中的其他火箭。天气随游戏存档保存。

## 安装与升级

1. 退出游戏，备份存档。将旧版 MultiWeatherEngine 和开发版 Cirrus 的整个模组目录移出 `Mods`，避免重复加载。v2.4 的配置和着色器不适用于 v2.5。
2. 解压发布包，将 `MultiWeatherEngine` 文件夹放入 `Mods`，确认路径为 `Mods/MultiWeatherEngine/MultiWeatherEngine.dll`。开发版用户可从备份复制原有的 `settings.json` 到新目录。
3. 进入飞行界面，按 **F7** 打开面板。**F8** 切换气象条，**F9** 查看预报。

## 追踪一场风暴

打开 **F7 → 管理**，按来源或尺度筛选并点选系统。点击「定位到 HUD」后收起面板，沿箭头追踪风暴中心。距离按行星表面的最短弧长计算。可以独立调整强度，也可以在四秒内点击两次删除目标。

![MultiWeatherEngine 管理页实机画面](Engine/manager.jpg)

## 版本与源码

v2.5 的源代码、内嵌云图、测试和构建脚本位于 [Engine](Engine)。在该目录运行 `./Build.ps1 -Game '游戏安装目录'`，追加 `-Check` 可运行气候模型测试。根目录原有工程保留为 v2.4 历史代码。

游戏采用一维行星表面及高度剖面模拟，天气强度与能见度是游戏近似。Hypercane 为假想情景。

注：本mod2.5版由gpt6.3astra制作，历时50小时+（用掉半个plus周额度）
