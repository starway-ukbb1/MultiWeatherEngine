using SFS.World;
using UnityEngine;

namespace MultiWeatherEngine;

// 风暴下方贴地阴云灰区：替代全屏后处理灰化，只在风暴云底下方叠一块柔边灰影，
// 随云体淡入淡出，不遮挡地面与附属现象细节。
public class StormGroundShade : MonoBehaviour
{
	private static Material _mat;
	private static Texture2D _tex;
	private GameObject _go;
	private Mesh _mesh;
	private readonly Vector3[] _verts = new Vector3[4];
	private float _lastEx = -1f, _lastY0 = -1f, _lastY1 = -1f;

	public static bool Available => StormShaderCloud.BillboardShader != null;

	private static Texture2D SoftTex()
	{
		if (_tex != null) return _tex;
		const int N = 32;
		Texture2D t = new Texture2D(N, N);
		Color[] px = new Color[N * N];
		for (int y = 0; y < N; y++)
		{
			for (int x = 0; x < N; x++)
			{
				float fx = 1f - Mathf.Abs((x + 0.5f) / N * 2f - 1f);
				float fy = 1f - Mathf.Abs((y + 0.5f) / N * 2f - 1f);
				float a = Mathf.SmoothStep(0f, 1f, fx) * Mathf.SmoothStep(0f, 1f, fy);
				px[y * N + x] = new Color(1f, 1f, 1f, a);
			}
		}
		t.SetPixels(px);
		t.Apply();
		t.wrapMode = TextureWrapMode.Clamp;
		_tex = t;
		return t;
	}

	private void Ensure()
	{
		if (_go != null) return;
		_go = new GameObject("MWE_GroundShade");
		MeshFilter mf = _go.AddComponent<MeshFilter>();
		_mesh = new Mesh { name = "MWEGroundShade" };
		_mesh.MarkDynamic();
		mf.sharedMesh = _mesh;
		MeshRenderer mr = _go.AddComponent<MeshRenderer>();
		if (_mat == null)
		{
			_mat = new Material(StormShaderCloud.BillboardShader);
			_mat.mainTexture = SoftTex();
			_mat.renderQueue = StormRenderer.TopQueueCloud - 2;
			_mat.SetFloat("_Curve", 0f);
			_mat.SetFloat("_QuadX", 1f);
		}
		mr.sharedMaterial = _mat;
		mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		mr.receiveShadows = false;
		mr.sortingOrder = StormRenderer.TopSortingBase + 10;
		_mesh.vertices = _verts;
		_mesh.uv = new Vector2[4]
		{
			new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f)
		};
		_mesh.triangles = new int[6] { 0, 1, 2, 0, 2, 3 };
		_mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e8f, 1e8f, 1e8f));
	}

	public void SetVisible(bool v)
	{
		if (_go != null && _go.activeSelf != v) _go.SetActive(v);
	}

	public void FrameUpdate(WeatherSystem s, Vector3 anchor, Vector2 alignOrigin, bool farAbs,
		float farAbsS, int layer, float spawnAnimT)
	{
		if (!Available || s == null || s.planet == null || !TyphoonConfig.I.visuals)
		{
			SetVisible(false);
			return;
		}
		Ensure();
		float alpha = 0.42f * (float)TyphoonConfig.I.cloudOpacity * Mathf.Clamp01(spawnAnimT)
			* (float)s.CloudFade() * s.MergeFade();
		if (alpha < 0.01f)
		{
			SetVisible(false);
			return;
		}
		float k = farAbs ? farAbsS / 10000f : 1f;
		float ex = StormShaderCloud.BoundRadius(s) * 0.92f * k;
		float shadeH = Mathf.Max(60f, (float)s.Hbase * 0.72f);
		float y0 = -12f * k;
		float y1 = shadeH * k;
		float tol = Mathf.Max(0.001f, ex * 0.0005f);
		if (Mathf.Abs(ex - _lastEx) > tol || Mathf.Abs(y0 - _lastY0) > tol || Mathf.Abs(y1 - _lastY1) > tol)
		{
			_lastEx = ex; _lastY0 = y0; _lastY1 = y1;
			_verts[0] = new Vector3(-ex, y0, 0f);
			_verts[1] = new Vector3(-ex, y1, 0f);
			_verts[2] = new Vector3(ex, y1, 0f);
			_verts[3] = new Vector3(ex, y0, 0f);
			_mesh.vertices = _verts;
		}
		_mat.SetColor("_Color", new Color(0.16f, 0.18f, 0.22f, alpha));
		Double2 stormC = s.MergedStormC();
		Vector2 cen = WorldView.ToLocalPosition(stormC);
		Vector3 pos = anchor + new Vector3((cen.x - alignOrigin.x) * k, (cen.y - alignOrigin.y) * k, 0f);
		_go.layer = layer;
		_go.transform.position = pos;
		_go.transform.rotation = Quaternion.Euler(0f, 0f, StormShaderCloud.GroundTiltDeg(s));
		_go.transform.localScale = Vector3.one;
		if (!_go.activeSelf) _go.SetActive(true);
	}

	private void OnDestroy()
	{
		if (_mesh != null) Destroy(_mesh);
	}
}
