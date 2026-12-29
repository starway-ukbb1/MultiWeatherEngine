using System;
using System.Collections.Generic;
using SFS.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MultiWeatherEngine;

// 统一涡柱组件：龙卷风 8 种 variant（0 标准 / 1 楔形 / 2 绳状 / 3 水龙卷 /
// 4 陆龙卷 / 5 多涡旋 / 6 卫星 / 7 阵风旋）+ rope-out 消散态 + 尘卷风共用一套 3D raymarch。
// 形态来自 MWE_龙卷风体积云预览器.html 与 bundle 内 MWE/VortexColumn：
// 单调缓增漏斗（无 2D 大喇叭口）+ 螺旋肋纹 + 底部卷尘裙 + 墙云 + 多涡子涡 + 紧 z 包围 48 步。
// 尺度与逻辑层同源：TornadoRefR=min(Rmax,4000)、TornadoSizeK(fx)、Hbase/Htop、FxAnchor。
// bundle 缺失时 Available=false → StormRenderer 回退原 2D 漏斗粒子。
public class StormVortexCloud : MonoBehaviour
{
	// 矩形 quad，局部 y=0 即地面点：x∈[-0.50,0.50]，y∈[-0.10, uH*1.36+0.12]，
	// GameObject 锚点放在地面并绕地面点贴地旋转 → 涡柱底严格贴地，顶部融入云底。
	private const float QuadHalfX = 0.50f;
	private const float QuadYMin = -0.20f;
	private const int MaxSlots = 8;
	private static Material _mat;
	public static bool Available => StormShaderCloud.VortexShader != null;

	private static readonly Bounds BigBounds = new Bounds(Vector3.zero, new Vector3(1e8f, 1e8f, 1e8f));
	private static readonly int PQuadX = Shader.PropertyToID("_QuadX");
	private static readonly int PQuadYMin = Shader.PropertyToID("_QuadYMin");
	private static readonly int PQuadYMax = Shader.PropertyToID("_QuadYMax");
	private static readonly int PZBox = Shader.PropertyToID("_ZBox");
	private static readonly int PSteps = Shader.PropertyToID("_Steps");
	private static readonly int PSeed = Shader.PropertyToID("_Seed");
	private static readonly int PAlpha = Shader.PropertyToID("_Alpha");
	private static readonly int PH = Shader.PropertyToID("uH");
	private static readonly int PRTop = Shader.PropertyToID("uRTop");
	private static readonly int PRBot = Shader.PropertyToID("uRBot");
	private static readonly int PRib = Shader.PropertyToID("uRib");
	private static readonly int PSpin = Shader.PropertyToID("uSpin");
	private static readonly int PDust = Shader.PropertyToID("uDust");
	private static readonly int PSway = Shader.PropertyToID("uSway");
	private static readonly int PGround = Shader.PropertyToID("uGround");
	private static readonly int PAbsorb = Shader.PropertyToID("uAbsorb");
	private static readonly int PCurve = Shader.PropertyToID("uCurve");
	private static readonly int PRope = Shader.PropertyToID("uRope");
	private static readonly int PWall = Shader.PropertyToID("uWall");
	private static readonly int PTopFade = Shader.PropertyToID("uTopFade");
	private static readonly int PWallSpan = Shader.PropertyToID("uWallSpan");
	private static readonly int PSubN = Shader.PropertyToID("uSubN");
	private static readonly int PSubR = Shader.PropertyToID("uSubR");
	private static readonly int PSubW = Shader.PropertyToID("uSubW");
	private static readonly int PSubSpin = Shader.PropertyToID("uSubSpin");
	private static readonly int PTime = Shader.PropertyToID("uTime");
	private static readonly int PWallCol = Shader.PropertyToID("uWallCol");
	private static readonly int PCoreCol = Shader.PropertyToID("uCoreCol");

	private sealed class Slot
	{
		public GameObject go;
		public Mesh mesh;
		public MeshRenderer mr;
		public MaterialPropertyBlock mpb;
		public readonly Vector3[] verts = new Vector3[4];
		public float lastEx = -1f;
		public float lastY0 = -1f;
		public float lastY1 = -1f;
	}

	private readonly List<Slot> _slots = new List<Slot>();
	private static bool _logged;

	private Slot GetSlot(int i)
	{
		while (_slots.Count <= i)
		{
			GameObject go = new GameObject("MWE_VortexColumn_" + _slots.Count);
			MeshFilter mf = go.AddComponent<MeshFilter>();
			Mesh mesh = new Mesh { name = "MWEVortexColumn" };
			mesh.MarkDynamic();
			mf.sharedMesh = mesh;
			MeshRenderer mr = go.AddComponent<MeshRenderer>();
			if (_mat == null)
			{
				_mat = new Material(StormShaderCloud.VortexShader);
				// 排在体积云/billboard 之前：漏斗顶部先画，再由超级单体云底覆盖，
				// 自然"藏入"云中；地面处无云遮挡，涡柱主体照常可见
				_mat.renderQueue = StormRenderer.TopQueueCloud - 1;
			}
			mr.sharedMaterial = _mat;
			mr.shadowCastingMode = ShadowCastingMode.Off;
			mr.receiveShadows = false;
			mr.sortingOrder = StormRenderer.TopSortingBase + 20;
			Slot slot = new Slot { go = go, mesh = mesh, mr = mr, mpb = new MaterialPropertyBlock() };
			// 必须先写 vertices 再写 uv / triangles：Unity 按顶点数校验 UV 与索引范围，
			// 顺序反了会报 "Mesh.uv is out of bounds" 和 "VertexCount: 0"。
			mesh.vertices = slot.verts;
			mesh.uv = new Vector2[4]
			{
				new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f)
			};
			mesh.triangles = new int[6] { 0, 1, 2, 0, 2, 3 };
			mesh.bounds = BigBounds;
			_slots.Add(slot);
		}
		return _slots[i];
	}

	public void SetVisible(bool v)
	{
		for (int i = 0; i < _slots.Count; i++)
		{
			if (_slots[i].go.activeSelf != v) _slots[i].go.SetActive(v);
		}
	}

	private void HideAll()
	{
		SetVisible(false);
	}

	// 统一入口：在 StormRenderer.LateUpdate 云层之后调用（near/far 与 backGO 同锚点同坐标系）。
	public void FrameUpdate(WeatherSystem s, Vector3 anchor, Vector2 alignOrigin, bool farAbs,
		float farAbsS, 		int layer, float alphaMul, float spawnAnimT)
	{
		if (!Available || s == null || s.planet == null)
		{
			HideAll();
			return;
		}
		float groundTilt = StormShaderCloud.GroundTiltDeg(s);
		// 自适应贴弧曲率：涡柱以 hCol 为归一化高度基准，uCurve = hCol / 行星半径
		float vCurve = Mathf.Clamp((float)(s.Hbase + (s.Htop - s.Hbase) * 0.08) / Mathf.Max((float)s.planet.Radius, 1000f), 0f, 0.25f);
		int used = 0;
		float tReal = Time.realtimeSinceStartup;
		float k = farAbs ? farAbsS / 10000f : 1f;
		Color wallCol = new Color(0.86f, 0.89f, 0.97f, 1f);
		Color coreCol = new Color(0.96f, 0.98f, 1f, 1f);

		// === 1. 龙卷实例（8 种 variant + rope-out） ===
		for (int i = 0; i < s.tornadoes.Count && used < MaxSlots; i++)
		{
			WeatherSystem.FxInst fx = s.tornadoes[i];
			if (fx.strength <= 0.05 || Math.Min(fx.phase, fx.strength) <= 0.04) continue;
			double grow = Math.Min(fx.phase, fx.strength);
			int variant = fx.variant;
			bool ropeOut = fx.dissolving;
			double sizeK = s.TornadoSizeK(fx);
			double torRef = s.TornadoRefR;
			// 漏斗顶对齐宿主「实际可见云底」并上插 6% 藏入云中：
			// 不再用统一 Hbase+8%，各宿主（超单 3D / 飑线贴图 / MCS 贴图）云底显形高度不同，
			// 旧口径在贴图宿主上会差 300~600m 导致漏斗顶悬空
			double torRise = (s.Htop - s.Hbase) * 0.08;
			double hCol = StormShaderCloud.VisibleCloudBase(s) * 1.06;
			if (hCol < 100.0) hCol = 100.0;
			float heightK = (variant == 7) ? 0.6f : 1f;   // gustnado 矮（无深对流）
			float uH = (float)grow * heightK;
			double hBot = hCol * (1.0 - uH);

			// 连续 rope-out：原 dissolving 一触发就把半径瞬切 0.4×、uRope 瞬切 1，
			// 现在随 strength 下降平滑变细 + 底部先透，避免消散瞬间硬跳
			float ropeK = ropeOut ? Mathf.Clamp01(1f - (float)(fx.strength / 0.85f)) : 0f;
			double ropeMul = (variant == 2) ? 1.0 : (1.0 - 0.60 * ropeK);
			// 与 BuildBack 原 2D 漏斗口径一致：地面 r=0.024、云底 r=0.109 × TornadoRefR × sizeK
			// 真·龙卷合并后环流宽度骤增（Hamilton County 2014 实测合并后宽度≈6×原直径）
			double mergeW = 1.0 + 0.65 * fx.widthBoost;
			double rTop = torRef * 0.109 * sizeK * ropeMul * mergeW;
			double rBot = torRef * 0.024 * sizeK * ropeMul * mergeW;
			// 归一化到 hCol（quad 半宽 = hCol × QuadHalfQ）
			// 极端楔形/EF5 顶半径不得超过可见云底高度的 1.4 倍，否则漏斗宽于云高、
			// 包围盒与采样步长都会失控；顶/底等比收敛保持漏斗锥度
			float rawRTop = (float)(rTop / hCol);
			float capK = rawRTop > 1.40f ? (1.40f / rawRTop) : 1f;
			float uRTop = rawRTop * capK;
			float uRBot = (float)(rBot / hCol) * capK;

			wallCol = new Color(0.86f, 0.89f, 0.97f, 1f);
			coreCol = new Color(0.96f, 0.98f, 1f, 1f);
			float dust = 0.55f;
			if (variant == 3)
			{
				wallCol = new Color(0.90f, 0.94f, 0.98f, 1f);
				coreCol = new Color(0.97f, 0.99f, 1f, 1f);
				dust = 0.15f;   // 水龙卷：白水雾，无地面扬尘
			}
			else if (variant == 4 || variant == 7)
			{
				wallCol = new Color(0.74f, 0.66f, 0.52f, 1f);
				coreCol = new Color(0.84f, 0.79f, 0.68f, 1f);
				dust = 0.85f;   // 陆龙卷 / gustnado：土尘色
			}

			// 尘环/尘裙/卫星/多涡子涡都必须等漏斗接地后才出现（grow 0.95→1.0 短淡入）
			float groundK = Mathf.SmoothStep(0.95f, 1.0f, (float)grow);
			float subN = groundK > 0.01f ? ((variant == 5) ? 2f : ((variant == 6) ? 1f : 0f)) : 0f;
			float subR = 0f, subW = 0.3f, subSpin = 7.0f;
			if (subN > 0f)
			{
				double subRphys = ((variant == 5) ? torRef * 0.05 : torRef * 0.24) * sizeK;
				subR = Mathf.Clamp((float)(subRphys / hCol), 0.02f, 0.45f);
				subW = (variant == 5) ? 0.30f : 0.42f;
				subSpin = (variant == 5) ? 7.0f : 2.2f;
			}

			Double2 stormC = StormRenderer.FxAnchor(s, fx);
			Double2 radialP = stormC.normalized;
			Vector2 cen = WorldView.ToLocalPosition(stormC + radialP * hBot);
			// 与 backGO 完全同构：世界位置 = anchor + (顶点本地坐标 - alignOrigin) × k
			Vector3 pos = anchor + new Vector3((cen.x - alignOrigin.x) * k, (cen.y - alignOrigin.y) * k, 0f);

			Slot sl = GetSlot(used++);
			MaterialPropertyBlock mpb = sl.mpb;
			// 统一紧 z 包围 + 64 步：避免 rope-out 触发瞬间切换步数/包围导致画面闪跳
			// 动态 X 半宽：原固定 0.50 在楔形(sizeK=2.8)、EF5 超巨型、卫星子涡时把左右边缘硬切。
			// 覆盖漏斗顶(+尘裙 1.65×)、墙云 span、以及子涡轨道 + 子涡半径
			float quadHalfX = Mathf.Clamp(Mathf.Max(
				uRTop * 1.9f + 0.22f,
				0.26f,
				subR + uRTop * subW + 0.16f), 0.55f, 3.20f);
			mpb.SetFloat(PQuadX, quadHalfX);
			mpb.SetFloat(PQuadYMin, QuadYMin);
			mpb.SetFloat(PQuadYMax, uH * 1.36f + 0.12f);
			mpb.SetFloat(PZBox, Mathf.Max(0.20f, uRTop * 1.5f));
			mpb.SetFloat(PSteps, 64f);
			mpb.SetFloat(PSeed, (float)(fx.seed * 17.0) % 100f);
			// 消散末段（strength<0.35）整体渐隐，避免实例移除时突然消失
			float dissolveAlpha = ropeOut ? Mathf.Clamp01((float)(fx.strength / 0.35f)) : 1f;
			mpb.SetFloat(PAlpha, (float)TyphoonConfig.I.cloudOpacity * Mathf.Clamp01(alphaMul) * dissolveAlpha);
			mpb.SetFloat(PH, uH);
			mpb.SetFloat(PRTop, uRTop);
			mpb.SetFloat(PRBot, uRBot);
			mpb.SetFloat(PRib, 0.62f);
			mpb.SetFloat(PSpin, 0.8f + 0.4f * (float)(fx.seed % 10.0) / 10f);
			mpb.SetFloat(PDust, dust);
			// 龙卷同样以 S 形扭动表现游走（rope-out 时更明显），不靠整柱平移
			mpb.SetFloat(PSway, ropeOut ? 0.035f : 0.018f);
			mpb.SetFloat(PAbsorb, 4.2f);
			mpb.SetFloat(PCurve, vCurve);
			mpb.SetFloat(PGround, groundK);
			mpb.SetFloat(PRope, (variant == 2) ? 1f : ropeK);
			mpb.SetFloat(PWall, 0.85f);
			mpb.SetFloat(PTopFade, 1.05f);
			mpb.SetFloat(PWallSpan, 0.16f);
			mpb.SetFloat(PSubN, subN);
			mpb.SetFloat(PSubR, subR);
			mpb.SetFloat(PSubW, subW);
			mpb.SetFloat(PSubSpin, subSpin);
			mpb.SetFloat(PTime, tReal);
			mpb.SetVector(PWallCol, wallCol);
			mpb.SetVector(PCoreCol, coreCol);
			sl.mr.SetPropertyBlock(mpb);
			float arcDrop = 0.5f * vCurve * quadHalfX * quadHalfX;
			SetQuad(sl, (float)(hCol * quadHalfX * k), (float)(hCol * (QuadYMin - arcDrop) * k),
				(float)(hCol * (uH * 1.36f + 0.12f) * k), pos, layer, groundTilt);
		}

		// === 2. 尘卷风（12）：复用同一涡柱，晴空无墙云、顶端自动淡化 ===
		if (s.type == StormType.DustDevil && used < MaxSlots && s.planet != null)
		{
			double hCol = Math.Max(s.Htop, 100.0);
			float uH = 1f;
			// 尘卷风直径随 category 缩放（ApplyDustDevilScale 同步放大 Rmax/Htop）：
			// cat1≈18m、cat4≈76m（AMS 干线大型尘卷风 80-100m）、cat6≈119m
			double colR = StormShaderCloud.CloudRadius(s) * 0.28;
			Vector2 cen = WorldView.ToLocalPosition(s.MergedStormC());
			// 与 backGO 完全同构：世界位置 = anchor + (顶点本地坐标 - alignOrigin) × k
			Vector3 pos = anchor + new Vector3((cen.x - alignOrigin.x) * k, (cen.y - alignOrigin.y) * k, 0f);

			Slot sl = GetSlot(used++);
			MaterialPropertyBlock mpb = sl.mpb;
			mpb.SetFloat(PQuadX, QuadHalfX);
			mpb.SetFloat(PQuadYMin, QuadYMin);
			mpb.SetFloat(PQuadYMax, uH * 1.36f + 0.12f);
			// 尘卷风柱高仅 ~360m、半径 ~12m（归一化 0.033），必须紧 z 包围 + 64 步才不被漏采
			mpb.SetFloat(PZBox, 0.16f);
			mpb.SetFloat(PSteps, 64f);
			mpb.SetFloat(PSeed, 7f);
			mpb.SetFloat(PAlpha, (float)TyphoonConfig.I.cloudOpacity * Mathf.Clamp01(alphaMul));
			mpb.SetFloat(PH, 1f);
			float devRTop = (float)(colR * 0.42 / hCol);
			mpb.SetFloat(PRTop, devRTop);
			mpb.SetFloat(PRBot, (float)(colR * 0.10 / hCol));
			// 吸收按柱宽反比补偿（普通尘卷风 alpha ~0.19→~0.55，与龙卷同档）；
			// 大型尘卷风（cat>=3）现实沙尘载荷更重、视觉格外醒目，再按等级加浓到 ~0.75
			int bigCat = Mathf.Clamp(s.category - 2, 0, 4);
			float absorb = Mathf.Clamp(4.2f * (0.13f / Mathf.Max(devRTop, 0.018f)), 4.2f, 18f)
			             * (1f + 0.14f * bigCat);
			mpb.SetFloat(PAbsorb, Mathf.Clamp(absorb, 4.2f, 22f));
			mpb.SetFloat(PRib, 0.70f);
			mpb.SetFloat(PSpin, 1.25f);
			mpb.SetFloat(PDust, 0.95f + 0.05f * bigCat);
			// 尘卷风 S 形扭动：归一化幅度 0.06×柱高（普通 ~22m、大型 ~69m，约 1 个柱宽），
			// 底部严格锚地、向上渐大，双频反相避免机械正弦
			mpb.SetFloat(PSway, 0.06f);
			mpb.SetFloat(PGround, 1f);   // 尘卷风本身贴地生成
			mpb.SetFloat(PCurve, Mathf.Clamp((float)hCol / Mathf.Max((float)s.planet.Radius, 1000f), 0f, 0.25f));
			mpb.SetFloat(PRope, 0f);
			mpb.SetFloat(PWall, 0f);                 // 晴空尘卷风没有超级单体墙云
			mpb.SetFloat(PTopFade, 0.52f);           // 顶端自动完全消失（0.52→0.81 渐隐，顶部 19% 全透明）
			mpb.SetFloat(PWallSpan, 0.05f);
			mpb.SetFloat(PSubN, 0f);
			mpb.SetFloat(PSubR, 0f);
			mpb.SetFloat(PSubW, 0.3f);
			mpb.SetFloat(PSubSpin, 0f);
			mpb.SetFloat(PTime, tReal);
			mpb.SetVector(PWallCol, new Color(0.72f, 0.40f, 0.16f, 1f));
			mpb.SetVector(PCoreCol, new Color(0.92f, 0.66f, 0.36f, 1f));
			sl.mr.SetPropertyBlock(mpb);
			float devilCurve = Mathf.Clamp((float)hCol / Mathf.Max((float)s.planet.Radius, 1000f), 0f, 0.25f);
			float arcDrop = 0.5f * devilCurve * QuadHalfX * QuadHalfX;
			SetQuad(sl, (float)(hCol * QuadHalfX * k), (float)(hCol * (QuadYMin - arcDrop) * k),
				(float)(hCol * (uH * 1.36f + 0.12f) * k), pos, layer, groundTilt);
		}

		for (int i = used; i < _slots.Count; i++)
		{
			if (_slots[i].go.activeSelf) _slots[i].go.SetActive(false);
		}
		if (!_logged && used > 0)
		{
			_logged = true;
			Debug.Log("[MWE-VORTEX] 统一涡柱启用 slots=" + used + " Hbase=" + s.Hbase.ToString("F0")
				+ " Htop=" + s.Htop.ToString("F0")
				+ " visibleBase=" + StormShaderCloud.VisibleCloudBase(s).ToString("F0")
				+ " tornadoes=" + s.tornadoes.Count
				+ " dustDevil=" + (s.type == StormType.DustDevil)
				+ " cat=" + s.category + " groundTilt=" + groundTilt.ToString("F1"));
		}
	}

	private static void SetQuad(Slot sl, float ex, float y0, float y1, Vector3 pos, int layer, float groundTilt)
	{
		float tol = Mathf.Max(0.001f, ex * 0.0005f);
		if (Mathf.Abs(ex - sl.lastEx) > tol || Mathf.Abs(y0 - sl.lastY0) > tol || Mathf.Abs(y1 - sl.lastY1) > tol)
		{
			sl.lastEx = ex;
			sl.lastY0 = y0;
			sl.lastY1 = y1;
			// 矩形 quad：局部 y=0 就是地面点，UV 按 [y0,y1] 线性铺满
			sl.verts[0] = new Vector3(-ex, y0, 0f);
			sl.verts[1] = new Vector3(-ex, y1, 0f);
			sl.verts[2] = new Vector3(ex, y1, 0f);
			sl.verts[3] = new Vector3(ex, y0, 0f);
			sl.mesh.vertices = sl.verts;
		}
		sl.go.layer = layer;
		// pos 即地面点（grow=1 时 hBot=0）；旋转绕地面点 → 底部严格贴地
		sl.go.transform.position = pos;
		sl.go.transform.rotation = Quaternion.Euler(0f, 0f, groundTilt);
		sl.go.transform.localScale = Vector3.one;
		if (!sl.go.activeSelf) sl.go.SetActive(true);
	}

	private void OnDestroy()
	{
		for (int i = 0; i < _slots.Count; i++)
		{
			if (_slots[i].mesh != null) UnityEngine.Object.Destroy(_slots[i].mesh);
		}
		_slots.Clear();
	}
}
