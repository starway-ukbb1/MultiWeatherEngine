using System;
using System.IO;
using SFS.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MultiWeatherEngine;

// 渲染架构 C —— 3D 体积云 raymarching（离线预览器 MWE_风暴形态预览器.html 的精确移植）。
// 每场风暴一块覆盖投影范围的 quad，fragment 内以 3D 归一化密度场 raymarch 28~32 步，
// 17 类形态函数、气旋完全注入式动态、C1~C6 强度演进与预览器逐行一致。
// 原 mod 的粒子云（canopy/cloud）与天空灰布在 StormRenderer 中已关闭；雨/龙卷/下暴等附属现象照旧。
// bundle 缺失时 Available=false → StormRenderer 自动回退粒子云（安全降级）。
public class StormShaderCloud : MonoBehaviour
{
	private static bool _tried;
	// 全拆分：7 个 3D 单形态 shader 按 17 类索引存表，未使用的槽为 null
	private static readonly Shader[] SHADERS = new Shader[17];
	private static readonly Material[] MATS = new Material[17];
	public static bool Available => SHADERS[0] != null;
	public static Shader VortexShader;
	public static Shader BillboardShader;
	public static Shader DownburstShader;

	private static readonly string[] SHADER_NAMES = new string[17]
	{
		"MWE/Storm00_Typhoon", "MWE/Storm01_Cell", "MWE/Storm02_Multicell", "MWE/Storm03_Supercell",
		null, null, null, null, null, null, null, null,
		null, "MWE/Storm13_Firestorm", null, "MWE/Storm15_PolarVortex", "MWE/Storm16_Megastorm"
	};

	// 运行时可调（TyphoonConfig.Load 里同步）
	public static float TiltDeg = 90f;
	public static int Steps = 28;
	// 互斥模式：false=全侧面（uCut=0），true=全剖面（uCut=1）；设置页切换，不作距离自动切换
	public static bool SectionMode = false;

	// === 全 mod 唯一视觉半径口径 ===
	// CloudRho = 0.84：体积云可视盘半径 = 0.84 × Rmax（即 2.8 × 3/10 现实尺度）。
	// 渲染层（云 quad、雨幕、下击暴流、阵风锋、雨眼、剔除包围球、剖面阈值）与逻辑层视觉表现
	// 全部以 CloudRadius(s) 为唯一长度单位；物理风场仍以 WeatherSystem.Rmax（最大风速半径）为准。
	public const float CloudRho = 0.84f;
	public const float ShaderBoundQ = 2.90f;

	public static float CloudRadius(WeatherSystem s)
	{
		if (s == null) return 1000f;
		int idx = (int)s.type;
		if (idx < 0 || idx >= TABLE.Length) idx = 0;
		Shape p = TABLE[idx];
		float lineMul = p.lineMul > 0f ? p.lineMul : 1f;
		return (float)(Math.Max(s.Rmax, 1.0) * CloudRho * p.r * lineMul);
	}

	// shader 密度场硬包围半径（含西侧水汽输送带 q.x=-2.40），亦为全 mod 统一风暴视觉外缘
	public static float BoundRadius(WeatherSystem s)
	{
		return CloudRadius(s) * ShaderBoundQ;
	}

	// 渲染侧「实际可见云底」高度（米，相对地面）：逻辑 Hbase 只是云密度起点，
	// shader/billboard 的 hEnv = smoothstep(0,0.22,yn) 会让云体在 Hbase 之上一段才显形，
	// 且 3D 体积云(uH×CloudR) 与 9 类贴图(uh×CloudR) 的显形高度差异可达数百~上千米。
	// 龙卷顶与墙云必须对齐这里，才能在各宿主系统上都真正"接进"云底。
	// 云底淡入固定物理高度（米）：≈现实 267m（×0.3 换算），与 Rmax 解耦。
	// 旧实现按相对云高 0.22 淡入，云高正比于水平 CloudR，MCS 等大系统被抬高 1km+（bug）。
	public const float CloudBaseFadeMeters = 80f;

	public static float VisibleCloudBase(WeatherSystem s)
	{
		return (s == null) ? 300f : (float)s.Hbase + CloudBaseFadeMeters;
	}

	// 贴地表旋转：返回风暴中心处「行星径向向上」在屏幕平面内相对竖直方向的旋转角（度）。
	// 侧视贴图与涡柱是垂直云柱/云带，必须随行星曲率贴合地表，否则在球面边缘会歪斜。
	public static float GroundTiltDeg(WeatherSystem s)
	{
		if (s == null || s.planet == null) return 0f;
		try
		{
			Double2 c = s.MergedStormC();
			Vector2 p0 = WorldView.ToLocalPosition(c);
			Vector2 p1 = WorldView.ToLocalPosition(c + c.normalized * 1000.0);
			Vector2 up = p1 - p0;
			if (up.sqrMagnitude > 1e-8f)
			{
				up.Normalize();
				// Quaternion.Euler(0,0,ang) 把 (0,1) 转到 (-sin ang, cos ang)
				return Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg;
			}
		}
		catch { }
		return 0f;
	}

	public static void TryLoad(string modFolder)
	{
		if (_tried)
		{
			return;
		}
		_tried = true;
		try
		{
			byte[] embedded = MweResources.Read("MWE.mwe_shaders");
			AssetBundle bundle = embedded != null ? AssetBundle.LoadFromMemory(embedded) : null;
			if (bundle == null)
			{
				string path = Path.Combine(modFolder ?? string.Empty, "mwe_shaders");
				if (File.Exists(path)) bundle = AssetBundle.LoadFromFile(path);
			}
			if (bundle == null)
			{
				Debug.LogWarning("[MWE] mwe_shaders bundle 缺失 → 保留粒子云渲染");
				return;
			}
			Shader[] all = bundle.LoadAllAssets<Shader>();
			int n = 0;
			if (all != null)
			{
				foreach (Shader sh in all)
				{
					if (sh == null) continue;
					if (sh.name == "MWE/VortexColumn") { VortexShader = sh; n++; continue; }
					if (sh.name == "MWE/StormBillboard") { BillboardShader = sh; n++; continue; }
					if (sh.name == "MWE/DownburstVolume") { DownburstShader = sh; n++; continue; }
					for (int i = 0; i < SHADER_NAMES.Length; i++)
					{
						if (SHADER_NAMES[i] == sh.name) { SHADERS[i] = sh; n++; break; }
					}
				}
			}
			int ok = 0;
			for (int i = 0; i < SHADERS.Length; i++) if (SHADERS[i] != null) ok++;
			Debug.Log("[MWE] 拆分 shader bundle: " + n + " 个已加载，3D 天气 " + ok + "/7"
				+ "，涡柱=" + (VortexShader != null) + "，贴图=" + (BillboardShader != null)
				+ "，下击=" + (DownburstShader != null));
		}
		catch (Exception ex)
		{
			Debug.LogError("[MWE] shader bundle: " + ex);
		}
	}

	// 与预览器 STORMS 数组 0..16 严格一一对应
	private struct Shape
	{
		public float eye, spiral, line, anvil, wall, dust, fog, dens;
		public float r, h;
		public Color tint;
		public float strength, eyeIntact, arms, diffK, flow;
		public int eyeMode;
		public float cone, tilt, zoom, halfQ, lineMul;
	}

	private static readonly Shape[] TABLE = new Shape[17]
	{
		// 0 Typhoon
		new Shape { eye=1, spiral=1, dens=0.90f, r=1.00f, h=0.55f, tint=new Color(1,1,1),
			strength=0.75f, eyeIntact=0.85f, eyeMode=2, arms=2, diffK=0.55f, flow=1.15f, halfQ=1.60f },
		// 1 Cell
		new Shape { dens=1.20f, r=0.75f, h=0.70f, tint=new Color(1,1,1), halfQ=1.55f },
		// 2 Multicell
		new Shape { dens=1.10f, r=0.95f, h=0.65f, tint=new Color(1,1,1), halfQ=1.55f },
		// 3 Supercell
		new Shape { anvil=0.30f, wall=0.35f, dens=0.95f, r=0.95f, h=0.90f, tint=new Color(1,1,1), halfQ=1.55f },
		// 4 SquallLine
		new Shape { line=1, anvil=0.20f, dens=1.10f, r=1.30f, h=0.50f, tint=new Color(1,1,1), halfQ=1.80f, lineMul=1.4f },
		// 5 MCS
		new Shape { anvil=1, dens=0.95f, r=1.20f, h=0.60f, tint=new Color(1,1,1), halfQ=1.60f },
		// 6 DustStorm
		new Shape { line=0.50f, dust=1, dens=1.30f, r=1.40f, h=0.50f, tint=new Color(0.92f,0.75f,0.48f), halfQ=1.75f, lineMul=1.4f },
		// 7 ExtratropicalCyclone
		new Shape { spiral=0.70f, line=0.30f, anvil=0.30f, dens=1.05f, r=1.25f, h=0.50f, tint=new Color(1,1,1), halfQ=1.65f },
		// 8 WinterStorm
		new Shape { spiral=0.30f, anvil=0.40f, dens=1.00f, r=1.00f, h=0.55f, tint=new Color(0.95f,0.97f,1f), halfQ=1.60f },
		// 9 IceStorm
		new Shape { anvil=0.40f, dens=1.25f, r=0.90f, h=0.40f, tint=new Color(0.92f,0.96f,1f), halfQ=1.60f },
		// 10 DenseFog
		new Shape { fog=1, dens=1.20f, r=1.50f, h=0.50f, tint=new Color(0.96f,0.97f,1f), halfQ=1.60f },
		// 11 AtmosphericRiver
		new Shape { line=1, dens=0.90f, r=1.80f, h=0.35f, tint=new Color(1,1,1), halfQ=1.80f, lineMul=1.4f },
		// 12 DustDevil
		new Shape { dust=1, cone=1, dens=1.05f, r=0.18f, h=1.20f, tint=new Color(0.72f,0.40f,0.16f), tilt=90f, zoom=145f, halfQ=1.45f },
		// 13 Firestorm
		new Shape { anvil=0.50f, wall=1, dens=1.00f, r=1.15f, h=0.70f, tint=new Color(1,0.55f,0.28f), zoom=150f, halfQ=1.60f },
		// 14 Derecho
		new Shape { line=1, anvil=0.30f, dens=1.00f, r=1.60f, h=0.50f, tint=new Color(1,1,1), halfQ=1.85f, lineMul=1.4f },
		// 15 PolarVortex
		new Shape { eye=0.55f, spiral=1, wall=0.10f, dens=0.90f, r=1.40f, h=0.60f, tint=new Color(0.84f,0.90f,1f),
			strength=0.50f, eyeIntact=0.85f, eyeMode=0, arms=3, diffK=0.45f, flow=0.70f, halfQ=1.65f },
		// 16 Megastorm（r 1.50→1.15：云盘与 quad 同步收紧，避免云顶越过游戏 30km 卡门线）
		new Shape { eye=0.80f, spiral=1, anvil=0.40f, wall=0.05f, dens=1.00f, r=1.15f, h=0.80f, tint=new Color(0.86f,0.84f,0.94f),
			strength=1.00f, eyeIntact=0.70f, eyeMode=2, arms=4, diffK=0.80f, flow=1.00f, halfQ=1.70f },
	};

	// GB/T 19201-2006 六级强度 → 预览器 I（台风视觉云型演进）
	private static float TyphoonStrength(double vmax)
	{
		if (vmax < 17.2) return 0.05f;   // C1 TD
		if (vmax < 24.5) return 0.25f;   // C2 TS
		if (vmax < 32.7) return 0.42f;   // C3 STS
		if (vmax < 41.5) return 0.58f;   // C4 TY
		if (vmax < 51.0) return 0.75f;   // C5 STY
		return 0.95f;                    // C6 SuperTY / Hypercane
	}

	private GameObject _go;
	private Mesh _mesh;
	private MeshRenderer _mr;
	private MaterialPropertyBlock _mpb;
	private readonly Vector3[] _verts = new Vector3[4];
	private double _advT;
	private double _lastWT = -1.0;
	private float _seed = -1f;
	private float _lastEx = -1f;   // 顶点脏检查：矩形 quad 尺寸不变时跳过每帧网格上传
	private float _lastY0 = -1f;
	private float _lastY1 = -1f;
	private int _matShape = -1;    // 当前已绑定的单形态材质索引
	// 台风结构实时平滑过渡：强度 I 与超级飓风态 H 逐帧阻尼，
	// 使 C1~C6 → C7 的结构变化（CDO、成眼、眼半径、云顶高度场、外缘羽流）连续演进而非突变
	private float _strengthSmooth = -1f;
	private float _hyperSmooth = -1f;
	private bool _loggedHyper;
	private static readonly bool[] Logged = new bool[17];

	private static readonly int PQuadHalfQ = Shader.PropertyToID("_QuadHalfQ");
	private static readonly int PQuadYMin = Shader.PropertyToID("_QuadYMin");
	private static readonly int PQuadYMax = Shader.PropertyToID("_QuadYMax");
	private static readonly int PTilt = Shader.PropertyToID("_Tilt");
	private static readonly int PZoom = Shader.PropertyToID("_Zoom");
	private static readonly int PSteps = Shader.PropertyToID("_Steps");
	private static readonly int PSeed = Shader.PropertyToID("_Seed");
	private static readonly int PAlpha = Shader.PropertyToID("_Alpha");
	private static readonly int PEye = Shader.PropertyToID("uEye");
	private static readonly int PSpiral = Shader.PropertyToID("uSpiral");
	private static readonly int PLine = Shader.PropertyToID("uLine");
	private static readonly int PAnvil = Shader.PropertyToID("uAnvil");
	private static readonly int PWall = Shader.PropertyToID("uWall");
	private static readonly int PDust = Shader.PropertyToID("uDust");
	private static readonly int PFog = Shader.PropertyToID("uFog");
	private static readonly int PDens = Shader.PropertyToID("uDens");
	private static readonly int PR = Shader.PropertyToID("uR");
	private static readonly int PH = Shader.PropertyToID("uH");
	private static readonly int PMulti = Shader.PropertyToID("uMulti");
	private static readonly int PCone = Shader.PropertyToID("uCone");
	private static readonly int PDiffK = Shader.PropertyToID("uDiffK");
	private static readonly int PFlow = Shader.PropertyToID("uFlowSpeed");
	private static readonly int PStrength = Shader.PropertyToID("uStrength");
	private static readonly int PHyper = Shader.PropertyToID("uHyper");
	private static readonly int PEyeBlend = Shader.PropertyToID("uEyeBlend");
	private static readonly int PEyeIntact = Shader.PropertyToID("uEyeIntact");
	private static readonly int PArms = Shader.PropertyToID("uArms");
	private static readonly int PShape = Shader.PropertyToID("uShape");
	private static readonly int PCut = Shader.PropertyToID("uCut");
	private static readonly int PEyeMode = Shader.PropertyToID("uEyeMode");
	private static readonly int PTime = Shader.PropertyToID("uTime");
	private static readonly int PBaseFade = Shader.PropertyToID("uBaseFade");
	private static readonly int PCurve = Shader.PropertyToID("uCurve");
	private static readonly int PTopFade = Shader.PropertyToID("uTopFade");
	private static readonly int PAsymFade = Shader.PropertyToID("uAsymFade");
	private static readonly int PTint = Shader.PropertyToID("uTint");

	private static readonly Bounds BigBounds = new Bounds(Vector3.zero, new Vector3(1e8f, 1e8f, 1e8f));

	public void SetVisible(bool v)
	{
		if (_go != null && _go.activeSelf != v)
		{
			_go.SetActive(v);
		}
	}

	public void FrameUpdate(WeatherSystem s, Vector3 anchor, bool farAbs, float farAbsS, int layer, float alphaMul,
		float cutBlend)
	{
		if (!Available || s == null || s.planet == null)
		{
			SetVisible(false);
			return;
		}
		if (_go == null)
		{
			Build();
		}
		// 平流时间：游戏世界时间差（钳 30s 防时间加速甩云）
		try
		{
			double wt = WorldTime.main.worldTime;
			if (_lastWT < 0.0) _lastWT = wt;
			double d = wt - _lastWT;
			_lastWT = wt;
			if (d < 0.0) d = 0.0;
			else if (d > 30.0) d = 30.0;
			_advT = (_advT + d) % 100000.0;
		}
		catch { }

		// 台风分层崩溃：云体用 CloudFade（先退），雨幕继续用 DissolveFade（晚退）
		float alpha = (float)TyphoonConfig.I.cloudOpacity * Mathf.Clamp01(alphaMul)
			* (float)s.CloudFade() * s.MergeFade();
		if (alpha <= 0.003f)
		{
			SetVisible(false);
			return;
		}

		int idx = (int)s.type;
		if (idx < 0 || idx >= TABLE.Length) idx = 0;
		if (SHADERS[idx] == null)
		{
			SetVisible(false);
			return;
		}
		EnsureMaterial(idx);
		Shape p = TABLE[idx];
		bool isTyphoon = (idx == 0);
		bool isCyclone = (idx == 0 || idx == 15 || idx == 16);

		// 目标强度与超级飓风态（仅 Typhoon 有 C7；hypercane 由 WeatherSystem 手动/海温触发）
		float targetHyper = (isTyphoon && s.hypercane) ? 1f : 0f;
		float targetStrength = isTyphoon
			? Mathf.Lerp(TyphoonStrength(s.Vmax), 1f, targetHyper)
			: p.strength;
		if (_strengthSmooth < 0f)
		{
			_strengthSmooth = targetStrength;
			_hyperSmooth = targetHyper;
		}
		else
		{
			// 指数阻尼（时间常数 ≈0.56s，约 1.7s 完成 95% 结构演进）
			float damp = 1f - Mathf.Exp(-Mathf.Clamp(Time.deltaTime, 0f, 0.1f) * 1.8f);
			_strengthSmooth += (targetStrength - _strengthSmooth) * damp;
			_hyperSmooth += (targetHyper - _hyperSmooth) * damp;
		}
		float strength = _strengthSmooth;
		float hyper = _hyperSmooth;
		float diffK = isCyclone ? p.diffK * (0.7f + 0.6f * strength) : p.diffK;
		float flow = isCyclone ? p.flow * (0.6f + 0.7f * strength) : p.flow;
		float eyeIntact = p.eyeIntact;
		int eyeMode = p.eyeMode;
		// 云卷眼(Banding) → 塌陷眼(Subsidence) 连续混合：与预览器 eyeBlendAuto 同曲线，
		// 强度演进与 Hypercane 切换全程无整数跳变（旧 eyeMode 在 I=0.58 处瞬切已移除）
		float eyeBlend = isTyphoon ? Mathf.Lerp(Mathf.SmoothStep(0.50f, 0.82f, strength), 1f, hyper) : 0f;
		if (isTyphoon)
		{
			eyeIntact = Mathf.Clamp(0.60f + 0.35f * Mathf.InverseLerp(0.42f, 0.95f, strength), 0.55f, 0.95f);
			eyeIntact = Mathf.Lerp(eyeIntact, 0.95f, hyper);
			try
			{
				eyeIntact *= Mathf.Clamp(0.75f + 0.25f * (float)WeatherSystem.Clamp01((s.energy - 20.0) / 60.0), 0.75f, 1f);
				// 热机熄火：眼内下沉消失，上升气流侵入眼区 → 眼墙填塞
				eyeIntact *= 1f - Mathf.Clamp01((float)s.collapseEye);
			}
			catch { }
		}

		Color tint = p.tint;
		if (idx != 6 && idx != 12 && idx != 13 && s.atmoClass == 1)
		{
			tint = Color.Lerp(tint, new Color(1f, 0.93f, 0.75f), 0.8f);
		}
		else if (s.atmoClass == 2)
		{
			tint = Color.Lerp(tint, new Color(0.95f, 0.72f, 0.62f), 0.35f);
		}

		if (_seed < 0f) _seed = UnityEngine.Random.value * 100f;

		// 尘卷风 12 不再固化的 72°，与全局视角一致（默认 90° 侧视）
		float tilt = TiltDeg;
		// quad 半宽必须覆盖 shader 包围盒 B=uR*ShaderBoundQ：台风西侧水汽带伸到 q.x=-2.40，
		// 旧 halfQ≈1.90 会在 x≈-1.90 把云直接切出一条硬竖边（左侧硬截断的真正根因）
		float halfQ = Mathf.Max(p.halfQ + Mathf.Abs(Mathf.Sin(tilt * Mathf.Deg2Rad)) * p.h * 0.55f, ShaderBoundQ);
		// 缩放基准：Rmax 是最大风速半径（眼壁），云体外缘约 2.8 Rmax（线状风暴更宽）
		// lineMul 未显式设置的形态默认为 1.0（结构体默认值 0 会导致 uRMeter=0 → quad 尺寸为 0）
		float uRMeter = CloudRadius(s);

		_mpb.SetFloat(PQuadHalfQ, halfQ);
		_mpb.SetFloat(PTilt, tilt);
		_mpb.SetFloat(PZoom, (idx == 12 || idx == 13) ? p.zoom : 120f);
		// 气旋类（台风/极地涡旋/超级风暴）shapeField 噪声开销远高于其余形态，
		// 降步数止血（36→23），光学厚度由 stepLen 增大自动守恒
		float steps = (idx == 0 || idx == 15 || idx == 16) ? Mathf.Max(20f, Steps * 0.65f) : Steps;
		_mpb.SetFloat(PSteps, steps);
		_mpb.SetFloat(PSeed, _seed);
		_mpb.SetFloat(PAlpha, alpha);
		_mpb.SetFloat(PEye, p.eye);
		_mpb.SetFloat(PSpiral, p.spiral);
		_mpb.SetFloat(PLine, p.line);
		_mpb.SetFloat(PAnvil, p.anvil);
		_mpb.SetFloat(PWall, p.wall);
		_mpb.SetFloat(PDust, p.dust);
		_mpb.SetFloat(PFog, p.fog);
		_mpb.SetFloat(PDens, p.dens);
		_mpb.SetFloat(PR, 1.0f);
		// 高度口径统一到逻辑层 Htop：旧实现用 p.h×uRMeter，超级风暴 0.80×48km=38.5km
		// 越过游戏 30km 卡门线，且与逻辑 Htop=5.4km 差 7 倍。
		// 现按 1.5×Htop/uRMeter 推导（1.5 为侧视可读性垂直夸张），超飓风 uH 不再下跌，
		// 台风 ≈0.53、超级风暴 ≈0.23（云顶 ~6.8km），17 类高度与逻辑层严格同域。
		float uH = (idx == 12) ? p.h
			: Mathf.Clamp(1.5f * (float)s.Htop / Mathf.Max(uRMeter, 1f), 0.10f, 0.85f);
		// 高层云顶先塌：深对流瓦解后云顶高度塌降，低层残余环流保留
		float topFade = (idx == 0) ? Mathf.Clamp01((float)s.collapseTop) : 0f;
		float asymFade = (idx == 0) ? Mathf.Clamp01((float)s.collapseLow) : 0f;
		if (topFade > 0f) uH *= 1f - 0.45f * topFade;
		_mpb.SetFloat(PH, uH);
		_mpb.SetFloat(PTopFade, topFade);
		_mpb.SetFloat(PAsymFade, asymFade);
		// 矩形 quad：侧视(tilt=90°)仅覆盖云体 y∈[-0.15, uH+0.32]，
		// 相比旧 ±2.65 方形省掉约 80~90% 无效片元；俯视(tilt→0°)回退到全 ±2.65 覆盖
		float ct = Mathf.Abs(Mathf.Cos(tilt * Mathf.Deg2Rad));
		// 自适应贴弧：SFS 地球半径 315km、大气 30km，云盘边缘弧高 x²/(2R) 可达 1~3km。
		// uCurve = CloudR / 行星半径，shader 内 p.y += 0.5*uCurve*p.x² 让云底沿球面弯曲；
		// quad 下界同步下移最大弧高，避免下弯的云底被裁掉。
		float uCurve = Mathf.Clamp(uRMeter / Mathf.Max((float)s.planet.Radius, 1000f), 0f, 0.25f);
		float arcDrop = 0.5f * uCurve * halfQ * halfQ;
		float qYMin = Mathf.Lerp(-0.15f - arcDrop, -halfQ, ct);
		float qYMax = Mathf.Lerp(uH + 0.32f, halfQ, ct);
		_mpb.SetFloat(PQuadYMin, qYMin);
		_mpb.SetFloat(PQuadYMax, qYMax);
		_mpb.SetFloat(PCurve, uCurve);
		// 固定 80m 云底淡入（归一化为 uBaseFade），与水平尺度解耦
		_mpb.SetFloat(PBaseFade, Mathf.Clamp(CloudBaseFadeMeters / Mathf.Max(uH * uRMeter, 1f), 0.01f, 0.22f));
		_mpb.SetFloat(PMulti, idx == 2 ? 1f : 0f);
		_mpb.SetFloat(PCone, p.cone);
		_mpb.SetFloat(PDiffK, diffK);
		_mpb.SetFloat(PFlow, flow);
		_mpb.SetFloat(PStrength, strength);
		_mpb.SetFloat(PHyper, hyper);
		_mpb.SetFloat(PEyeBlend, eyeBlend);
		_mpb.SetFloat(PEyeIntact, eyeIntact);
		_mpb.SetFloat(PArms, p.arms > 0f ? p.arms : 2f);
		_mpb.SetInt(PShape, idx);
		// uCut 0..1 连续：shader 切片半厚从 B 平滑收窄到 0.035*uR，剖面切换无整数跳变
		_mpb.SetFloat(PCut, Mathf.Clamp01(cutBlend));
		_mpb.SetInt(PEyeMode, eyeMode);
		_mpb.SetFloat(PTime, (float)_advT);
		_mpb.SetColor(PTint, tint);
		_mr.SetPropertyBlock(_mpb);

		// 几何：紧贴云体的矩形 quad，far 绝对顶点模式与 StormRenderer 一致预乘 farAbsS/10000
		float k = farAbs ? farAbsS / 10000f : 1f;
		float ex = uRMeter * halfQ * k;
		float y0 = uRMeter * qYMin * k;
		float y1 = uRMeter * qYMax * k;
		if (Mathf.Abs(ex - _lastEx) > Mathf.Max(0.001f, ex * 0.0005f)
			|| Mathf.Abs(y0 - _lastY0) > Mathf.Max(0.001f, ex * 0.0005f)
			|| Mathf.Abs(y1 - _lastY1) > Mathf.Max(0.001f, ex * 0.0005f))
		{
			_lastEx = ex;
			_lastY0 = y0;
			_lastY1 = y1;
			_verts[0] = new Vector3(-ex, y0, 0f);
			_verts[1] = new Vector3(-ex, y1, 0f);
			_verts[2] = new Vector3(ex, y1, 0f);
			_verts[3] = new Vector3(ex, y0, 0f);
			_mesh.vertices = _verts;
		}

		if (!Logged[idx])
		{
			Logged[idx] = true;
			_loggedHyper = targetHyper > 0.5f;
			Debug.Log("[MWE3D] shape=" + idx + " supported=" + SHADERS[idx].isSupported
				+ " Vmax=" + s.Vmax.ToString("F1") + " I=" + strength.ToString("F2")
				+ " H=" + hyper.ToString("F2") + " uH=" + uH.ToString("F3")
				+ " Htop=" + s.Htop.ToString("F0") + " Hbase=" + s.Hbase.ToString("F0")
				+ " uR=" + uRMeter.ToString("F0") + " halfQ=" + halfQ.ToString("F2")
				+ " tilt=" + tilt.ToString("F1") + " alpha=" + alpha.ToString("F3")
				+ " ex=" + ex.ToString("F0") + " farAbs=" + farAbs + " farAbsS=" + farAbsS.ToString("F3")
				+ " layer=" + layer + " steps=" + Steps + " cut=" + Mathf.Clamp01(cutBlend).ToString("F2")
				+ " groundTilt=" + GroundTiltDeg(s).ToString("F1")
				+ " outerR=" + BoundRadius(s).ToString("F0"));
		}
		else if (isTyphoon && (targetHyper > 0.5f) != _loggedHyper && (hyper > 0.98f || hyper < 0.02f))
		{
			_loggedHyper = targetHyper > 0.5f;
			Debug.Log("[MWE3D-HYPER] shape=0 hyper=" + targetHyper.ToString("F0")
				+ " I=" + strength.ToString("F2") + " H=" + hyper.ToString("F2")
				+ " Vmax=" + s.Vmax.ToString("F1") + " cut=" + Mathf.Clamp01(cutBlend).ToString("F2"));
		}

		_go.layer = layer;
		_go.transform.position = anchor;
		// 贴弧统一由 shader 内 p.y += 0.5*uCurve*p.x² 与 qYMin 下扩承担；
		// 再叠加 quad 绕中心旋转会让边缘产生两倍弧高，一侧悬空一侧埋地（贴地错位）
		_go.transform.rotation = Quaternion.identity;
		_go.transform.localScale = Vector3.one;
		SetVisible(true);
	}

	// 全拆分：每类形态对应一个静态共享材质，切换形态只换 sharedMaterial 引用，
	// 不每帧 new Material，也不会在 OnDestroy 误销毁其它实例共用的材质。
	private void EnsureMaterial(int idx)
	{
		if (_matShape == idx && _mr.sharedMaterial != null) return;
		if (MATS[idx] == null)
		{
			Material mat = new Material(SHADERS[idx]);
			mat.renderQueue = StormRenderer.TopQueueCloud;
			MATS[idx] = mat;
		}
		_mr.sharedMaterial = MATS[idx];
		_matShape = idx;
	}

	private void Build()
	{
		_go = new GameObject("MWE_StormVolume3D");
		MeshFilter mf = _go.AddComponent<MeshFilter>();
		_mesh = new Mesh { name = "MWEStormVolume3D" };
		_mesh.MarkDynamic();
		mf.sharedMesh = _mesh;
		_mr = _go.AddComponent<MeshRenderer>();
		_mr.shadowCastingMode = ShadowCastingMode.Off;
		_mr.receiveShadows = false;
		_mr.sortingOrder = StormRenderer.TopSortingBase + 21;
		_mpb = new MaterialPropertyBlock();
		Vector2[] uvs = new Vector2[4]
		{
			new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f)
		};
		int[] tris = new int[6] { 0, 1, 2, 0, 2, 3 };
		_mesh.vertices = _verts;
		_mesh.uv = uvs;
		_mesh.triangles = tris;
		_mesh.bounds = BigBounds;
	}

	private void OnDestroy()
	{
		if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
	}
}
