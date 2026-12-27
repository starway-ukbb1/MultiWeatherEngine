using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace MultiWeatherEngine;

public class TyphoonConfig
{
	public static TyphoonConfig I = new TyphoonConfig();

	private static string path;

	// 结构整理（现实性审计）：以下旧版尺度参数已成死字段，全部删除——
	// eyewallRadiusAsPlanetFraction / eyewallRadiusMinMeters / eyewallRadiusMaxMeters
	// （被 WeatherSystem.TyphoonEyeR(category) 与 TypeSpec.rmaxFrac 取代）、
	// outerRadiusMultiplier（Router = Rmax×9 硬编码）、topHeightMin/Mid/MaxMeters
	// （被 TypeSpec.htopFrac + 强度映射取代，Load() 里还专门强行覆写它们以中和旧 json）、
	// updraftFraction（被 TypeSpec.updraft 取代）、driftSpeed（被 TypeSpec.vmaxMs 派生取代）。
	// 旧 json 里残留这些键会被 Newtonsoft 忽略，不影响读取。

	public double outflowFraction = 0.75;

	public double gustAmplitude = 0.35;

	public double spawnLeadDistanceMeters = 60000.0;

	public bool cameraShake = true;

	public double cameraShakeScale = 1.0;

	public bool affectAstronauts = true;

	public bool visuals = true;

	// 地图标记（M 地图视图显示风暴点+标签）：
	public bool mapMarkers = true;

	// 天气音效（程序化合成雷声/风声/雨声，无需音频文件）：
	public bool weatherAudio = true;        // 音效总开关
	public float weatherVolume = 0.8f;      // 音效音量 0-1

	public int canopyPuffs = 1500;

	public int cloudPuffs = 1100;

	// 3D 体积云（预览器 raymarching 移植）参数：
	// volumeTilt = 视角倾角（0=卫星俯视，90=侧视掠射），尘卷风固定 72° 不受此项影响；
	// volumeSteps = raymarch 采样步数（低配可降到 20）。
	// 云体尺度已固化为 StormShaderCloud.CloudRho = 0.84（3/10 现实尺度），不再作为运行时倍率。
	// volumeSectionMode = 互斥剖面模式：关=全侧面，开=全剖面（不再按距离自动切换）。
	// rainfall = 全局降雨量倍率（0~3，供设置页与 StarwayWeatherAPI 读写）。
	public float volumeTilt = 90f;
	public int volumeSteps = 36;
	public bool volumeSectionMode = false;
	public float rainfall = 1.0f;

	public int rainDrops = 1700;

	public double cloudOpacity = 0.95;

	public double rainOpacity = 0.85;

	public double rainScale = 1.0;

	public double skyOpacity = 0.78;

	public bool lightning = true;

	public bool hud = true;

	// 等级上限 + 消散产物开关（等级上限与消散产物讨论）：limitMaxCategory 关 =
	// chaos 模式（所有系统可自然升到 6 级）；residualLow 台风残余低压（逗点化+延长）；
	// muddyRain 泥雨（沙尘与雨混合染色）；cloudBaseErosion 云底侵蚀（消散从下往上散）。
	// 运行时读取免重启（逻辑/渲染每帧读字段）。
	public bool limitMaxCategory = true;

	public bool residualLow = true;

	public bool muddyRain = true;

	public bool cloudBaseErosion = true;

	// 附属现象现实配额（现实性审计）：开 = 按现实统计生成（仅约 1/3 风暴产龙卷、
	// 一生 1-3 个，下暴/阵风锋各 1-2 个，同时最多 2 个）；关 = 旧的高频连续生成
	// （成熟期几乎恒定挂满 4 龙卷，观赏性强但与现实差两个数量级）。
	public bool phenomenaRealism = true;

	// 风暴卷起的障碍物（树木 / 石头）：被风刮起后成为真实障碍物，撞击火箭时用游戏原生
	// DestructionReason.RocketCollision 摧毁它（失败菜单照常弹出）。树木只在绿地生成、
	// 石头任意陆地；海上无源。数量上限按风暴计（性能：每个最多 4 个 quad）。
	public bool stormDebris = true;
	public int debrisMaxPerStorm = 14;
	// 障碍物是否摧毁火箭（关 = 只做物理撞击的视觉与推挤，不触发解体）。
	public bool debrisHurtsRockets = true;
	// 龙卷内部能见度骤降（屏幕级沙尘遮蔽 + 后处理变暗偏褐）。
	public bool tornadoObscure = true;
	// 被云/雨包裹的逐型能见度骤降（开雾+灰化，按真实能见度距离：暴雨内<1km）。
	public bool rainObscure = true;

	// 自然生成（玩家易忽略的"随机刷新"参数，设置页可调）：
	// 间隔单位 = **游戏秒**（世界时间）：时间加速倍率越高 → 游戏时间推进越快 →
	// 生成同步快进（与生命周期/移动/升级同一套"时间加速=快进"语义）。
	// 默认 3600-10800（1-3 游戏小时一个对流系统）：现实一个 ~60km 半径区域内强对流
	// 生成事件就是一天数次这个量级。
	public bool naturalSpawn = true;           // 自然生成开关（关 = 只手动召唤）
	public float naturalSpawnMinSec = 3600f;   // 生成最小间隔（游戏秒）
	public float naturalSpawnMaxSec = 10800f;  // 生成最大间隔（游戏秒）
	public float naturalSpawnDistKm = 62f;     // 生成距离范围（km，距玩家 12km~此值）
	// 配置版本（一次性迁移用，见 Load）：3 = 生成间隔改按游戏时间计（分钟级默认值）。
	public int cfgVersion = 3;

	// 预生成（进存档/换星球时给当前行星播种，世界一进去就是活的）：
	public bool preSpawnEnabled = true;        // 预生成开关
	public int preSpawnCountPerPlanet = 2;     // 当前行星预生成数量（0 = 关）
	public float preSpawnTyphoonChance = 0.15f; // 台风占比（低，台风是大事件）


	// mod 目录（Load 时记下）：音频等资源文件按它定位（TyphoonConfig.Folder + 文件名）。
	public static string Folder;

	public static void Load(string modFolder)
	{
		if (string.IsNullOrEmpty(modFolder))
		{
			return;
		}
		Folder = modFolder;
		path = Path.Combine(modFolder, "typhoon_config.json");
		try
		{
			if (!File.Exists(path))
			{
				byte[] def = MweResources.Read("MWE.typhoon_config.json");
				if (def != null) File.WriteAllBytes(path, def);
			}
			if (File.Exists(path))
			{
				TyphoonConfig typhoonConfig = JsonConvert.DeserializeObject<TyphoonConfig>(File.ReadAllText(path));
				if (typhoonConfig != null)
				{
					// 结构整理：原在此处强行覆写 topHeight* 三个死字段以中和旧 json 的
					// 云顶模型参数；字段已删除（云顶模型现在完全由 TypeSpec.htopFrac +
					// 强度映射决定），旧 json 键被 Newtonsoft 直接忽略。
					// 一次性迁移（cfgVersion<3）：自然生成间隔由"现实秒"改为"游戏秒"口径，
					// 旧 json 的 30/70 秒在新口径下等于每 30-70 游戏秒生成一个风暴（过密）
					// → 重置为新默认 1-3 游戏小时。
					if (typhoonConfig.cfgVersion < 3)
					{
						typhoonConfig.naturalSpawnMinSec = 3600f;
						typhoonConfig.naturalSpawnMaxSec = 10800f;
						typhoonConfig.cfgVersion = 3;
					}
					I = typhoonConfig;
				}
			}
			File.WriteAllText(path, JsonConvert.SerializeObject((object)I, (Formatting)1));
		}
		catch (Exception ex)
		{
			Debug.LogWarning((object)("[Typhoon] config: " + ex.Message));
		}
		ApplyVolumeParams();
	}

	public static void ApplyVolumeParams()
	{
		StormShaderCloud.TiltDeg = Mathf.Clamp(I.volumeTilt, 0f, 90f);
		StormShaderCloud.Steps = Mathf.Clamp(I.volumeSteps, 12, 48);
		StormShaderCloud.SectionMode = I.volumeSectionMode;
	}

	// 设置页保存（在设置里加入自己的设置项）：设置页改动字段后写回 json。
	public static void Save()
	{
		try
		{
			if (!string.IsNullOrEmpty(path))
			{
				File.WriteAllText(path, JsonConvert.SerializeObject((object)I, (Formatting)1));
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning((object)("[Typhoon] config save: " + ex.Message));
		}
		finally
		{
			ApplyVolumeParams();
		}
	}
}
