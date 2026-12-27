using System;
using SFS.World;
using UnityEngine;

namespace MultiWeatherEngine;

/// <summary>
/// Starway Weather 外部接口（供其他 Mod / 控制台调用）。
/// 长度单位 = 米，风速 = m/s，降雨强度 = mm/h，位置 = 行星局部坐标（Double2）。
/// </summary>
public static class StarwayWeatherAPI
{
	public const string Version = "2.4.0";

	// ===== 全局参数（读写即时生效，并写入配置持久化） =====

	/// <summary>全局降雨量倍率 0~3（0=无雨，1=标准，与设置页滑块同源）。</summary>
	public static float Rainfall
	{
		get => Mathf.Clamp(TyphoonConfig.I.rainfall, 0f, 3f);
		set
		{
			TyphoonConfig.I.rainfall = Mathf.Clamp(value, 0f, 3f);
			TyphoonConfig.Save();
		}
	}

	/// <summary>云不透明度 0~1。</summary>
	public static float CloudOpacity
	{
		get => Mathf.Clamp((float)TyphoonConfig.I.cloudOpacity, 0f, 1f);
		set
		{
			TyphoonConfig.I.cloudOpacity = (double)Mathf.Clamp(value, 0f, 1f);
			TyphoonConfig.Save();
		}
	}

	/// <summary>互斥剖面模式：false=全侧面，true=全剖面（设置页切换）。</summary>
	public static bool SectionMode
	{
		get => TyphoonConfig.I.volumeSectionMode;
		set
		{
			TyphoonConfig.I.volumeSectionMode = value;
			StormShaderCloud.SectionMode = value;
			TyphoonConfig.Save();
		}
	}

	/// <summary>体积云视角倾角 0~90°（0=俯视，90=侧视）。</summary>
	public static float VolumeTilt
	{
		get => Mathf.Clamp(TyphoonConfig.I.volumeTilt, 0f, 90f);
		set
		{
			TyphoonConfig.I.volumeTilt = Mathf.Clamp(value, 0f, 90f);
			StormShaderCloud.TiltDeg = TyphoonConfig.I.volumeTilt;
			TyphoonConfig.Save();
		}
	}

	/// <summary>体积云 raymarch 采样步数 12~48。</summary>
	public static int VolumeSteps
	{
		get => Mathf.Clamp(TyphoonConfig.I.volumeSteps, 12, 48);
		set
		{
			TyphoonConfig.I.volumeSteps = Mathf.Clamp(value, 12, 48);
			StormShaderCloud.Steps = TyphoonConfig.I.volumeSteps;
			TyphoonConfig.Save();
		}
	}

	/// <summary>3D 体积云 shader bundle 是否可用（false 时自动回退粒子云）。</summary>
	public static bool Volume3DAvailable => StormShaderCloud.Available;

	// ===== 查询 =====

	public static int StormCount => TyphoonManager.systems == null ? 0 : TyphoonManager.systems.Count;

	public static WeatherSystem[] GetStorms()
	{
		return TyphoonManager.systems == null
			? Array.Empty<WeatherSystem>()
			: TyphoonManager.systems.ToArray();
	}

	public static WeatherSystem GetStorm(int index)
	{
		if (TyphoonManager.systems == null || index < 0 || index >= TyphoonManager.systems.Count)
		{
			return null;
		}
		return TyphoonManager.systems[index];
	}

	/// <summary>距离给定行星局部坐标（米）最近的风暴。</summary>
	public static WeatherSystem NearestStorm(Double2 planetLocalPos)
	{
		WeatherSystem best = null;
		double bestD = double.MaxValue;
		if (TyphoonManager.systems == null) return null;
		for (int i = 0; i < TyphoonManager.systems.Count; i++)
		{
			WeatherSystem s = TyphoonManager.systems[i];
			if (s == null || s.planet == null) continue;
			double d = (s.MergedStormC() - planetLocalPos).magnitude;
			if (d < bestD) { bestD = d; best = s; }
		}
		return best;
	}

	/// <summary>距离玩家最近的风暴（跨太阳系坐标，自动匹配玩家所在行星）。</summary>
	public static WeatherSystem NearestStormToPlayer()
	{
		Location loc = TyphoonManager.GetPlayerLocation();
		if (loc == null || loc.planet == null || TyphoonManager.systems == null) return null;
		try
		{
			double wt = WorldTime.main.worldTime;
			Double2 playerSolar = loc.planet.GetSolarSystemPosition(wt) + (Double2)loc.position;
			WeatherSystem best = null;
			double bestD = double.MaxValue;
			for (int i = 0; i < TyphoonManager.systems.Count; i++)
			{
				WeatherSystem s = TyphoonManager.systems[i];
				if (s == null || s.planet == null) continue;
				Double2 stormSolar = s.planet.GetSolarSystemPosition(wt) + (Double2)s.MergedStormC();
				double d = (stormSolar - playerSolar).magnitude;
				if (d < bestD) { bestD = d; best = s; }
			}
			return best;
		}
		catch
		{
			return null;
		}
	}

	/// <summary>风暴眼壁/核心峰值降雨强度估算（mm/h），已乘全局 Rainfall 倍率。</summary>
	public static float RainfallMmH(WeatherSystem s)
	{
		if (s == null) return 0f;
		if (WeatherSystem.IsFrozenPrecip(s.type)) return 0.8f * (float)s.Vmax * Rainfall;
		if (s.type == StormType.DenseFog || s.type == StormType.DustStorm || s.type == StormType.DustDevil)
		{
			return 0f;
		}
		float peak = (s.type == StormType.Typhoon) ? 1.6f : 0.9f;
		return Mathf.Clamp(peak * (float)s.Vmax, 0f, 240f) * Rainfall;
	}

	/// <summary>行星局部坐标处的降雨强度估算（mm/h，多风暴叠加），与渲染雨带径向剖面同构。</summary>
	public static float RainfallMmHAt(Double2 planetLocalPos)
	{
		float total = 0f;
		if (TyphoonManager.systems == null) return 0f;
		for (int i = 0; i < TyphoonManager.systems.Count; i++)
		{
			WeatherSystem s = TyphoonManager.systems[i];
			if (s == null || s.planet == null) continue;
			double d = (s.MergedStormC() - planetLocalPos).magnitude;
			double cloudR = StormShaderCloud.CloudRadius(s);
			double rC = d / Math.Max(cloudR, 1.0);
			if (rC > 1.64) continue;
			double eyeR = (s.type == StormType.Typhoon) ? WeatherSystem.TyphoonEyeR(s.category) / 2.8 : 0.0;
			if (eyeR <= 0.01) eyeR = 0.107;
			double inner = Math.Max(0.0, WeatherSystem.Clamp01((rC - eyeR * 0.75) / (eyeR * 0.40)));
			double profile = inner * (Math.Exp(-WeatherSystem.Pow2((rC - eyeR) / 0.089)) * 0.9
				+ Math.Exp(-WeatherSystem.Pow2((rC - 0.607) / 0.321)) * 0.5);
			profile *= 1.0 - WeatherSystem.Clamp01((rC - 1.15) / 0.49);
			total += RainfallMmH(s) * (float)Math.Min(1.0, profile);
		}
		return total;
	}

	/// <summary>行星局部坐标处的合成风速（m/s，含风眼静风与眼壁峰值）。</summary>
	public static float WindSpeedMs(Double2 planetLocalPos)
	{
		if (TyphoonManager.systems == null) return 0f;
		Double2 v = Double2.zero;
		for (int i = 0; i < TyphoonManager.systems.Count; i++)
		{
			WeatherSystem s = TyphoonManager.systems[i];
			if (s == null || s.planet == null) continue;
			v += s.SampleWind(planetLocalPos, false);
		}
		return (float)v.magnitude;
	}

	/// <summary>风暴一行摘要（类型 / 等级 / 峰值风 / 降雨强度）。</summary>
	public static string Describe(WeatherSystem s)
	{
		if (s == null) return "none";
		return WeatherSystem.TypeName(s.type) + " " + WeatherSystem.StrengthName(s.type, s.category)
			+ " | Vmax=" + s.Vmax.ToString("F1") + " m/s"
			+ " | Rain=" + RainfallMmH(s).ToString("F1") + " mm/h"
			+ (s.hypercane ? " | Hypercane" : "");
	}

	// ===== 操作 =====

	/// <summary>在指定位置生成一个风暴（silent=true，不刷菜单提示）。</summary>
	public static WeatherSystem Spawn(StormType type, Location at, int catBoost = 0, bool mature = true)
	{
		if (TyphoonManager.main == null || at == null) return null;
		return TyphoonManager.main.SpawnSystem(type, at, 0.0, catBoost, silent: true, mature: mature);
	}

	/// <summary>把台风推到 C7 超级飓风 Hypercane 态。</summary>
	public static bool MakeHypercane(WeatherSystem s)
	{
		if (s == null || s.type != StormType.Typhoon) return false;
		s.MakeHypercane();
		return true;
	}

	/// <summary>清空全部风暴及其渲染器。</summary>
	public static void ClearAllStorms()
	{
		TyphoonManager.main?.ClearAllSystems();
	}
}
