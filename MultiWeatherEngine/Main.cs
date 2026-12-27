using System;
using System.Reflection;
using HarmonyLib;
using ModLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MultiWeatherEngine;

public class Main : Mod
{
	public static Main main;

	public static Harmony harmony;

	public override string ModNameID => "MultiWeatherEngine";

	public override string DisplayName => "starway-weather";

	public override string Author => "starway";

	public override string MinimumGameVersionNecessary => "1.6";

	public override string ModVersion => "v2.4.0";

	// 音效修复（音量设置真正生效+雷声跟随音量+范围衰减 2.5Rmax 平方）、
	// 地图标记改矩形（尺寸对应 Rmax）、HUD/菜单只在飞行场景显示（退出世界自动清场）、
	// 性能优化（风圈脏标记/静态数组/StringBuilder/去装箱/FindAnyObjectByType）。
	public override string Description => "Spaceflight Simulator 天气 mod：17 类天气系统自然生成、演化、移动、合并与消亡。7 类 3D 体积云 + 9 类侧视贴图 + 统一 3D 涡柱与体积下击暴流，自适应贴行星弧度弯曲；真实化 Fujiwhara / 对流卷吸合并与台风分层崩溃。按 F6 打开气象菜单，设置页可调。";

	public override void Early_Load()
	{
		// IL_000b: Unknown result type (might be due to invalid IL or missing references)
		// IL_0015: Expected O, but got Unknown
		main = this;
		try
		{
			harmony = new Harmony("workbuddy.multiweatherengine");
			harmony.PatchAll(Assembly.GetExecutingAssembly());
			Debug.Log((object)"[Typhoon] Harmony patches applied.");
		}
		catch (Exception ex)
		{
			Debug.LogError((object)("[Typhoon] Harmony patch failed: " + ex));
		}
	}

	public override void Load()
	{
		// IL_0031: Unknown result type (might be due to invalid IL or missing references)
		// IL_0036: Unknown result type (might be due to invalid IL or missing references)
		// IL_0038: Expected O, but got Unknown
		// IL_0037: Unknown result type (might be due to invalid IL or missing references)
		// IL_0041: Expected O, but got Unknown
		try
		{
			TyphoonConfig.Load(((Mod)this).ModFolder);
		}
		catch (Exception ex)
		{
			Debug.LogError((object)("[Typhoon] config load failed: " + ex));
		}
		try
		{
			// 注册 SFS 设置页（Settings -> Mods Settings -> starway-weather，需 UITools）。
			TyphoonSettings.Setup();
		}
		catch (Exception ex)
		{
			Debug.LogWarning((object)("[Typhoon] settings page: " + ex.Message));
		}
			try
		{
			StormShaderCloud.TryLoad(((Mod)this).ModFolder);
			StormBillboard.TryLoad(((Mod)this).ModFolder);
		}
		catch (Exception ex)
		{
			Debug.LogError((object)("[Typhoon] shader bundle load failed: " + ex));
		}
	GameObject val = new GameObject("Typhoon Manager");
		Object.DontDestroyOnLoad((Object)val);
		val.AddComponent<TyphoonManager>();
		Debug.Log((object)("[Typhoon] " + ((Mod)this).ModVersion + " loaded. Press F6 in a world to open the weather menu."));
	}
}
