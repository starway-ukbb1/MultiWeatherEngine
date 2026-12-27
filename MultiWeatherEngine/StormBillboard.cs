using System.IO;
using SFS.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MultiWeatherEngine;

// 侧视动态不明显的 9 类天气：用离线烘焙的侧视贴图 quad 替代 28 步 raymarch。
// 贴图由 gen_billboards.py 按 StormCloud.shader 的 shapeField/density 侧视积分逐像素复现，
// 与体积云共用同一锚点、尺度、图层与 alpha 语义。
// 贴图不生效根因：旧版用内置 Sprites/Default 并试图 SetInt("_ZTest",0)，但该 shader 没有
// _ZTest 属性 → 深度测试恒开，贴图被地形/星空挡掉。现改走 bundle 内 MWE/StormBillboard
//（显式 ZTest Always + ZWrite Off），仅在 bundle 缺失时回退内置 shader。
public class StormBillboard : MonoBehaviour
{
	// 0 Typhoon / 1 Cell / 2 Multicell / 3 Supercell / 12 DustDevil / 13 Firestorm / 15 PolarVortex / 16 Megastorm
	// 保留 3D 体积 raymarch；其余 9 类侧视动态弱 → 贴图
	private static readonly bool[] BILLBOARD = new bool[17]
	{
		false, false, false, false, true, true, true, true, true,
		true, true, true, false, false, true, false, false
	};

	// 与 gen_billboards.py SPEC 的 uh 一致：烘焙贴图覆盖 [-2.65,+2.65]，云带在 [0,uh]
	private static readonly float[] UH = new float[17]
	{
		0f, 0f, 0f, 0f, 0.50f, 0.60f, 0.50f, 0.50f, 0.55f, 0.40f,
		0.50f, 0.35f, 0f, 0f, 0.50f, 0f, 0f
	};
	private const float BakeHalf = 2.65f;

	private static readonly Texture2D[] TEX = new Texture2D[17];
	private static bool _loggedTilt;
	private static bool loaded;
	public static bool Available => loaded;
	public static bool UseFor(int shape) => shape >= 0 && shape < 17 && BILLBOARD[shape] && TEX[shape] != null;
	public static float CloudUH(int shape) => shape >= 0 && shape < 17 ? UH[shape] : 0.5f;

	public static void TryLoad(string modFolder)
	{
		string dir = Path.Combine(modFolder ?? string.Empty, "textures");
		int n = 0;
		for (int i = 0; i < BILLBOARD.Length; i++)
		{
			if (!BILLBOARD[i]) continue;
			string fname = "side_" + i.ToString("00") + ".png";
			byte[] bytes = MweResources.Read("MWE." + fname);
			if (bytes == null)
			{
				string p = Path.Combine(dir, fname);
				if (File.Exists(p)) bytes = File.ReadAllBytes(p);
			}
			if (bytes == null) continue;
			try
			{
				Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
				if (t.LoadImage(bytes))
				{
					t.filterMode = FilterMode.Bilinear;
					t.wrapMode = TextureWrapMode.Clamp;
					TEX[i] = t;
					n++;
				}
			}
			catch { }
		}
		loaded = n > 0;
		Debug.Log("[MWE] 侧视贴图 billboard: " + n + "/9 类已加载");
	}

	private GameObject _go;
	private Mesh _mesh;
	private MeshRenderer _mr;
	private MaterialPropertyBlock _mpb;
	private const int ArcSegs = 16;   // 水平 16 段细分，供 shader 沿行星弧面下弯
	private readonly Vector3[] _verts = new Vector3[(ArcSegs + 1) * 2];
	private int _shape = -1;
	private float _lastEx = -1f;
	private float _lastY0 = -1f;
	private float _lastY1 = -1f;
	private static readonly Bounds BigBounds = new Bounds(Vector3.zero, new Vector3(1e8f, 1e8f, 1e8f));
	private static readonly int PColor = Shader.PropertyToID("_Color");
	private static readonly int PMainTex = Shader.PropertyToID("_MainTex");
	private static readonly int PZTest = Shader.PropertyToID("_ZTest");
	private static readonly int PCurve = Shader.PropertyToID("_Curve");
	private static readonly int PArcScale = Shader.PropertyToID("_ArcScale");
	private static readonly int PQuadX = Shader.PropertyToID("_QuadX");

	public void SetVisible(bool v)
	{
		if (_go != null && _go.activeSelf != v) _go.SetActive(v);
	}

	public void FrameUpdate(WeatherSystem s, Vector3 anchor, bool farAbs, float farAbsS, int layer,
		float alphaMul, float cutBlend)
	{
		int idx = (int)s.type;
		if (!UseFor(idx))
		{
			SetVisible(false);
			return;
		}
		if (_go == null) Build();
		if (_shape != idx)
		{
			_shape = idx;
			_mpb.SetTexture(PMainTex, TEX[idx]);
			// 按本类云带高度更新 17×2 网格的 UV.y（烘焙范围 [-2.65,2.65]）
			float v0 = (-0.08f + BakeHalf) / (2f * BakeHalf);
			float v1 = (UH[idx] + 0.14f + BakeHalf) / (2f * BakeHalf);
			Vector2[] uvs = _mesh.uv;
			for (int i = 0; i <= ArcSegs; i++)
			{
				uvs[i * 2] = new Vector2(uvs[i * 2].x, v0);
				uvs[i * 2 + 1] = new Vector2(uvs[i * 2 + 1].x, v1);
			}
			_mesh.uv = uvs;
		}
		float alpha = (float)TyphoonConfig.I.cloudOpacity * Mathf.Clamp01(alphaMul)
			* (float)s.DissolveFade() * s.MergeFade();
		if (alpha <= 0.003f)
		{
			SetVisible(false);
			return;
		}
		_mpb.SetColor(PColor, new Color(1f, 1f, 1f, alpha));

		float k = farAbs ? farAbsS / 10000f : 1f;
		float cr = StormShaderCloud.CloudRadius(s);
		float ex = cr * StormShaderCloud.ShaderBoundQ * k;
		// 自适应贴弧：水平 16 段细分顶点在 shader 内按 x²/(2R) 下弯
		float uCurve = Mathf.Clamp(cr / Mathf.Max((float)s.planet.Radius, 1000f), 0f, 0.25f);
		_mpb.SetFloat(PCurve, uCurve);
		_mpb.SetFloat(PArcScale, ex / StormShaderCloud.ShaderBoundQ);
		_mpb.SetFloat(PQuadX, StormShaderCloud.ShaderBoundQ);
		_mr.SetPropertyBlock(_mpb);
		// 矩形 quad：只画贴图实际有云带的 y∈[-0.08, uh+0.14]，UV 反算回原 [-2.65,2.65] 烘焙范围，
		// 无需重烘焙贴图即可砍掉 ~80~90% 空白片元
		float qYMin = -0.08f;
		float qYMax = UH[idx] + 0.14f;
		float y0 = cr * qYMin * k;
		float y1 = cr * qYMax * k;
		if (Mathf.Abs(ex - _lastEx) > Mathf.Max(0.001f, ex * 0.0005f)
			|| Mathf.Abs(y0 - _lastY0) > Mathf.Max(0.001f, ex * 0.0005f)
			|| Mathf.Abs(y1 - _lastY1) > Mathf.Max(0.001f, ex * 0.0005f))
		{
			_lastEx = ex;
			_lastY0 = y0;
			_lastY1 = y1;
			for (int i = 0; i <= ArcSegs; i++)
			{
				float u = (float)i / ArcSegs;
				float x = (u * 2f - 1f) * ex;
				_verts[i * 2] = new Vector3(x, y0, 0f);
				_verts[i * 2 + 1] = new Vector3(x, y1, 0f);
			}
			_mesh.vertices = _verts;
		}
		_go.layer = layer;
		_go.transform.position = anchor;
		// 贴地表旋转：云带沿行星径向竖直，随球面曲率贴合地面
		float tilt = StormShaderCloud.GroundTiltDeg(s);
		_go.transform.rotation = Quaternion.Euler(0f, 0f, tilt);
		if (!_loggedTilt)
		{
			_loggedTilt = true;
			Debug.Log("[MWE-BB] 贴地旋转首次生效 shape=" + idx + " groundTilt=" + tilt.ToString("F1"));
		}
		_go.transform.localScale = Vector3.one;
		SetVisible(true);
	}

	private void Build()
	{
		_go = new GameObject("MWE_StormBillboard");
		MeshFilter mf = _go.AddComponent<MeshFilter>();
		_mesh = new Mesh { name = "MWEStormBillboard" };
		_mesh.MarkDynamic();
		mf.sharedMesh = _mesh;
		_mr = _go.AddComponent<MeshRenderer>();
		Shader sh = StormShaderCloud.BillboardShader
			?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
		Material mat = new Material(sh);
		mat.renderQueue = StormRenderer.TopQueueCloud;
		// 只有显式声明 _ZTest 属性的 shader 才会响应 SetInt；专用 MWE/StormBillboard 已在
		// SubShader 里写死 ZTest Always，无需此行，仅内置 shader 回退路径尝试设置。
		if (StormShaderCloud.BillboardShader == null)
		{
			mat.SetInt(PZTest, StormRenderer.ZTestAlways);
		}
		_mr.sharedMaterial = mat;
		_mr.shadowCastingMode = ShadowCastingMode.Off;
		_mr.receiveShadows = false;
		_mr.sortingOrder = StormRenderer.TopSortingBase + 21;
		_mpb = new MaterialPropertyBlock();
		// 必须先写 vertices：Unity 按顶点数校验 UV/三角形，顺序反了会报
		// "Mesh.uv is out of bounds" 和 "VertexCount: 0"，导致 quad 无三角形完全不渲染
		//（飑线等 9 类侧视贴图不显示的真正根因）。
		_mesh.vertices = _verts;
		Vector2[] uvs = new Vector2[(ArcSegs + 1) * 2];
		for (int i = 0; i <= ArcSegs; i++)
		{
			float u = (float)i / ArcSegs;
			uvs[i * 2] = new Vector2(u, 0f);
			uvs[i * 2 + 1] = new Vector2(u, 1f);
		}
		_mesh.uv = uvs;
		int[] tris = new int[ArcSegs * 6];
		for (int i = 0; i < ArcSegs; i++)
		{
			int b = i * 2;
			tris[i * 6] = b;
			tris[i * 6 + 1] = b + 1;
			tris[i * 6 + 2] = b + 3;
			tris[i * 6 + 3] = b;
			tris[i * 6 + 4] = b + 3;
			tris[i * 6 + 5] = b + 2;
		}
		_mesh.triangles = tris;
		_mesh.bounds = BigBounds;
	}

	private void OnDestroy()
	{
		if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
		if (_mr != null && _mr.sharedMaterial != null) UnityEngine.Object.Destroy(_mr.sharedMaterial);
	}
}
