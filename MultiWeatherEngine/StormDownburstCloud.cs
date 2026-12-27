using System;
using System.Collections.Generic;
using SFS.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MultiWeatherEngine;

// 下击暴流 3D 体积化（DownburstVolume.shader，Ivan 1986 涡环 + 重力流）。
// 契约：单一单调前进量 uGrow（单位 H，恒速 0.42/s，永不倒放）；
// 柱锋 yFront=uH*(1-1.06*uGrow) 在 uGrow≈0.943 触地，出流外缘同速外推；
// 微下击暴流 uGrow 终值 1.45（≈6km 直径），宏下击暴流 1.81（≈8.4km 直径）；
// 到达终值保持 ≥8s，期间 uTime 注入流动继续翻卷；uDecay 独立驱动自上而下退 + 余尘由内向外扫空。
// bundle 缺失时 Available=false → StormRenderer 回退 2D 下击暴流。
public class StormDownburstCloud : MonoBehaviour
{
	private const int MaxSlots = 8;
	private static Material _mat;
	public static bool Available => StormShaderCloud.DownburstShader != null;

	private static readonly Bounds BigBounds = new Bounds(Vector3.zero, new Vector3(1e8f, 1e8f, 1e8f));
	private static readonly int PQuadX = Shader.PropertyToID("_QuadX");
	private static readonly int PQuadYMin = Shader.PropertyToID("_QuadYMin");
	private static readonly int PQuadYMax = Shader.PropertyToID("_QuadYMax");
	private static readonly int PZBox = Shader.PropertyToID("_ZBox");
	private static readonly int PSteps = Shader.PropertyToID("_Steps");
	private static readonly int PSeed = Shader.PropertyToID("_Seed");
	private static readonly int PAlpha = Shader.PropertyToID("_Alpha");
	private static readonly int PH = Shader.PropertyToID("uH");
	private static readonly int PR = Shader.PropertyToID("uR");
	private static readonly int PGrow = Shader.PropertyToID("uGrow");
	private static readonly int PSway = Shader.PropertyToID("uSway");
	private static readonly int PSpread = Shader.PropertyToID("uSpread");
	private static readonly int PDecay = Shader.PropertyToID("uDecay");
	private static readonly int PCurve = Shader.PropertyToID("uCurve");
	private static readonly int PTime = Shader.PropertyToID("uTime");
	private static readonly int PShaftCol = Shader.PropertyToID("uShaftCol");
	private static readonly int PDustCol = Shader.PropertyToID("uDustCol");

	private sealed class Slot
	{
		public GameObject go;
		public Mesh mesh;
		public MeshRenderer mr;
		public MaterialPropertyBlock mpb;
		public readonly Vector3[] verts = new Vector3[4];
		public float lastEx = -1f, lastY0 = -1f, lastY1 = -1f;
	}

	private sealed class State
	{
		public float grow;
		public float hold;
		public float decay;
		public float growEnd;
	}

	private readonly List<Slot> _slots = new List<Slot>();
	private readonly Dictionary<WeatherSystem.FxInst, State> _states = new Dictionary<WeatherSystem.FxInst, State>();
	private static bool _logged;

	private Slot GetSlot(int i)
	{
		while (_slots.Count <= i)
		{
			GameObject go = new GameObject("MWE_DownburstVolume_" + _slots.Count);
			MeshFilter mf = go.AddComponent<MeshFilter>();
			Mesh mesh = new Mesh { name = "MWEDownburstVolume" };
			mesh.MarkDynamic();
			mf.sharedMesh = mesh;
			MeshRenderer mr = go.AddComponent<MeshRenderer>();
			if (_mat == null)
			{
				_mat = new Material(StormShaderCloud.DownburstShader);
				_mat.renderQueue = StormRenderer.TopQueueCloud - 1;
			}
			mr.sharedMaterial = _mat;
			mr.shadowCastingMode = ShadowCastingMode.Off;
			mr.receiveShadows = false;
			mr.sortingOrder = StormRenderer.TopSortingBase + 20;
			Slot slot = new Slot { go = go, mesh = mesh, mr = mr, mpb = new MaterialPropertyBlock() };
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

	public void FrameUpdate(WeatherSystem s, Vector3 anchor, Vector2 alignOrigin, bool farAbs,
		float farAbsS, int layer, float alphaMul, float spawnAnimT)
	{
		if (!Available || s == null || s.planet == null)
		{
			SetVisible(false);
			return;
		}
		float dt = Mathf.Min(Time.deltaTime, 0.1f);
		float tReal = Time.realtimeSinceStartup;
		float k = farAbs ? farAbsS / 10000f : 1f;
		float groundTilt = StormShaderCloud.GroundTiltDeg(s);
		float colH = (float)(s.Hbase + (s.Htop - s.Hbase) * 0.4);
		if (colH < 100f) colH = 100f;
		float uCurve = Mathf.Clamp(colH / Mathf.Max((float)s.planet.Radius, 1000f), 0f, 0.25f);
		int used = 0;

		for (int i = 0; i < s.downbursts.Count && used < MaxSlots; i++)
		{
			WeatherSystem.FxInst fx = s.downbursts[i];
			if (fx.strength <= 0.05) continue;
			if (!_states.TryGetValue(fx, out State st))
			{
				// 微/宏尺度：由母体等级 + 种子派生，决定 uGrow 终值（出流范围）
				bool macro = fx.strength >= 0.90 || (fx.seed % 3.0) < 1.0;
				st = new State { grow = 0f, hold = 0f, decay = 0f, growEnd = macro ? 1.81f : 1.45f };
				_states[fx] = st;
			}
			// uGrow 单调恒速 0.42/s（永不倒放，与 fx.strength 衰减解耦）
			if (st.grow < st.growEnd)
			{
				st.grow = Mathf.Min(st.growEnd, st.grow + dt * 0.42f);
			}
			else if (st.decay < 1f)
			{
				st.hold += dt;
				float holdTime = fx.dissolving ? 3.0f : 8.0f;
				if (st.hold >= holdTime)
				{
					st.decay = Mathf.Min(1f, st.decay + dt / 5.5f);
				}
			}
			if (st.decay >= 1f) continue;

			Double2 stormC = StormRenderer.FxAnchor(s, fx);
			Vector2 cen = WorldView.ToLocalPosition(stormC);
			Vector3 pos = anchor + new Vector3((cen.x - alignOrigin.x) * k, (cen.y - alignOrigin.y) * k, 0f);

			Slot sl = GetSlot(used++);
			MaterialPropertyBlock mpb = sl.mpb;
			// H/D 0.75–7.5 → uR ≈ 0.067–0.67，典型 0.20–0.40；由母体强度映射
			float uR = Mathf.Clamp(0.34f * (0.60f + 0.60f * (float)fx.strength), 0.20f, 0.45f);
			mpb.SetFloat(PQuadX, 3.20f);
			mpb.SetFloat(PQuadYMin, -0.45f);
			mpb.SetFloat(PQuadYMax, 1.35f);
			mpb.SetFloat(PZBox, 2.60f);
			mpb.SetFloat(PSteps, 56f);
			mpb.SetFloat(PSeed, (float)(fx.seed * 17.0) % 100f);
			mpb.SetFloat(PAlpha, (float)TyphoonConfig.I.cloudOpacity * Mathf.Clamp01(alphaMul));
			mpb.SetFloat(PH, 1f);
			mpb.SetFloat(PR, uR);
			mpb.SetFloat(PGrow, st.grow);
			mpb.SetFloat(PSway, 0.03f);
			mpb.SetFloat(PSpread, Mathf.Clamp(0.55f + 0.45f * (float)fx.strength, 0.55f, 1f));
			mpb.SetFloat(PDecay, st.decay);
			mpb.SetFloat(PCurve, uCurve);
			mpb.SetFloat(PTime, tReal);
			mpb.SetVector(PShaftCol, new Color(0.82f, 0.86f, 0.93f, 1f));
			mpb.SetVector(PDustCol, new Color(0.74f, 0.65f, 0.52f, 1f));
			sl.mr.SetPropertyBlock(mpb);

			float ex = 3.20f * colH * k;
			float arcDrop = 0.5f * uCurve * 3.20f * 3.20f;
			float y0 = (-0.45f - arcDrop) * colH * k;
			float y1 = 1.35f * colH * k;
			float tol = Mathf.Max(0.001f, ex * 0.0005f);
			if (Mathf.Abs(ex - sl.lastEx) > tol || Mathf.Abs(y0 - sl.lastY0) > tol || Mathf.Abs(y1 - sl.lastY1) > tol)
			{
				sl.lastEx = ex; sl.lastY0 = y0; sl.lastY1 = y1;
				sl.verts[0] = new Vector3(-ex, y0, 0f);
				sl.verts[1] = new Vector3(-ex, y1, 0f);
				sl.verts[2] = new Vector3(ex, y1, 0f);
				sl.verts[3] = new Vector3(ex, y0, 0f);
				sl.mesh.vertices = sl.verts;
			}
			sl.go.layer = layer;
			sl.go.transform.position = pos;
			sl.go.transform.rotation = Quaternion.Euler(0f, 0f, groundTilt);
			sl.go.transform.localScale = Vector3.one;
			if (!sl.go.activeSelf) sl.go.SetActive(true);
		}
		// 清理已消失实例的状态，避免长期累积
		if (_states.Count > s.downbursts.Count + 4)
		{
			List<WeatherSystem.FxInst> dead = null;
			foreach (var kv in _states)
			{
				if (!s.downbursts.Contains(kv.Key))
				{
					if (dead == null) dead = new List<WeatherSystem.FxInst>();
					dead.Add(kv.Key);
				}
			}
			if (dead != null) foreach (var d in dead) _states.Remove(d);
		}
		for (int i = used; i < _slots.Count; i++)
		{
			if (_slots[i].go.activeSelf) _slots[i].go.SetActive(false);
		}
		if (!_logged && used > 0)
		{
			_logged = true;
			Debug.Log("[MWE-DOWNBURST] 体积下击暴流启用 slots=" + used
				+ " colH=" + colH.ToString("F0") + " uCurve=" + uCurve.ToString("F4")
				+ " groundTilt=" + groundTilt.ToString("F1"));
		}
	}

	private void OnDestroy()
	{
		for (int i = 0; i < _slots.Count; i++)
		{
			if (_slots[i].mesh != null) UnityEngine.Object.Destroy(_slots[i].mesh);
		}
		_slots.Clear();
		_states.Clear();
	}
}
