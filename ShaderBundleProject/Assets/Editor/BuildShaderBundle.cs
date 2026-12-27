using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildShaderBundle
{
	// 全拆分：7 个 3D 单形态天气 shader + 统一涡柱 + 侧视贴图 = 9 个独立 shader
	private static readonly string[] SHADERS = new string[]
	{
		"Assets/MWEShaders/Storm00_Typhoon.shader",
		"Assets/MWEShaders/Storm01_Cell.shader",
		"Assets/MWEShaders/Storm02_Multicell.shader",
		"Assets/MWEShaders/Storm03_Supercell.shader",
		"Assets/MWEShaders/Storm13_Firestorm.shader",
		"Assets/MWEShaders/Storm15_PolarVortex.shader",
		"Assets/MWEShaders/Storm16_Megastorm.shader",
		"Assets/MWEShaders/VortexColumn.shader",
		"Assets/MWEShaders/DownburstVolume.shader",
		"Assets/MWEShaders/StormBillboard.shader",
	};

	public static void Build()
	{
		// SFS 1.7 运行 Vulkan；显式加入 Vulkan + D3D11 双变体
		PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
			new GraphicsDeviceType[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.Direct3D11 });
		PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);

		foreach (string asset in SHADERS)
		{
			Shader s = AssetDatabase.LoadAssetAtPath<Shader>(asset);
			if (s == null)
			{
				Debug.LogError("[MWE] shader asset not found: " + asset);
				EditorApplication.Exit(2);
				return;
			}
			bool hasErr = ShaderUtil.ShaderHasError(s);
			Debug.Log("[MWE] shader loaded=" + s.name + " supported=" + s.isSupported + " hasError=" + hasErr);
			foreach (var msg in ShaderUtil.GetShaderMessages(s))
			{
				Debug.Log("[MWE] SHADERMSG " + msg.severity + " line=" + msg.line + " : " + msg.message);
			}
			if (hasErr)
			{
				EditorApplication.Exit(3);
				return;
			}
		}

		string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
		string outDir = Path.Combine(projRoot, "Build");
		Directory.CreateDirectory(outDir);
		AssetBundleBuild abb = new AssetBundleBuild();
		abb.assetBundleName = "mwe_shaders";
		abb.assetNames = SHADERS;
		abb.addressableNames = SHADERS;
		BuildPipeline.BuildAssetBundles(outDir, new AssetBundleBuild[] { abb },
			BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);

		string bundle = Path.Combine(outDir, "mwe_shaders");
		string dest = Path.GetFullPath(Path.Combine(projRoot, "..", "MultiWeatherEngine", "mwe_shaders"));
		if (!File.Exists(bundle))
		{
			Debug.LogError("[MWE] bundle build failed: " + bundle);
			EditorApplication.Exit(4);
			return;
		}
		File.Copy(bundle, dest, true);
		Debug.Log("[MWE] bundle written: " + dest + " (" + new FileInfo(dest).Length + " bytes)");
		EditorApplication.Exit(0);
	}
}
