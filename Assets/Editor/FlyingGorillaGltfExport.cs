// Unity Editor pass that exports the v3.10 prefabs used by Flying_Gorilla_JS to glTF.
//
// Run  Flying Gorilla > Export glTF for JS  from the Unity menu bar.
// Output goes to Flying_Gorilla_JS/public/assets/models/<PrefabName>.glb.
//
// Requires UnityGLTF (com.unity.cloud.gltfast or KhronosGroup/UnityGLTF) in the
// project. The exporter is resolved by reflection so this file compiles even
// when the package is absent; it reports the missing package instead.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

public static class FlyingGorillaGltfExport
{
	// Relative to Application.dataPath (<repo>/Assets), so two levels up reaches src/.
	private const string OutputRelativePath = "../../Flying_Gorilla_JS/public/assets/models";

	private static readonly string[] ExtraPrefabs =
	{
		"Player Gorilla",
		"Ragdoll Player Gorilla",
		"Banana",
		"4 Banana",
		"Banana Rush Part Variant",
		"Banana Rush Stage Variant",
		"Diamond",
		"KskRing",
		"Confetti",
		"CrashParticle",
		"GetCoinParticle",
	};

	[MenuItem("Flying Gorilla/Export glTF for JS")]
	public static void ExportAll()
	{
		string outputDir = Path.GetFullPath(Path.Combine(Application.dataPath, OutputRelativePath));
		Directory.CreateDirectory(outputDir);

		var names = new HashSet<string>(ExtraPrefabs, StringComparer.Ordinal);
		foreach (var asset in LoadStagePartsAssets())
		{
			CollectNames(asset, names);
		}

		int exported = 0;
		int missing = 0;
		string only = Environment.GetEnvironmentVariable("FG_GLTF_ONLY");
		foreach (string name in names.OrderBy(value => value, StringComparer.Ordinal))
		{
			if (!string.IsNullOrEmpty(only) && Array.IndexOf(only.Split(','), name) < 0) continue;
			GameObject prefab = FindPrefab(name);
			if (prefab == null)
			{
				Debug.LogWarning($"glTF export: prefab not found: {name}");
				missing++;
				continue;
			}
			Debug.Log($"FGGLTF begin {name}");
			bool ok = ExportPrefab(prefab, Path.Combine(outputDir, name + ".glb"));
			Debug.Log($"FGGLTF end {name} ok={ok}");
			if (ok) exported++;
			else missing++;
		}

		Debug.Log($"FGGLTF result: exported={exported} skipped={missing} dir={outputDir}");
		AssetDatabase.Refresh();
	}

	private static IEnumerable<StagePartsAsset> LoadStagePartsAssets()
	{
		foreach (string guid in AssetDatabase.FindAssets("t:StagePartsAsset"))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			var asset = AssetDatabase.LoadAssetAtPath<StagePartsAsset>(path);
			if (asset != null) yield return asset;
		}
	}

	private static void CollectNames(StagePartsAsset asset, HashSet<string> names)
	{
		AddName(asset.nullChunk, names);
		AddName(asset.goalChunk, names);
		AddName(asset.badBackground, names);
		AddRange(asset.seedStageRandomPartPrefabs, names);
		AddRange(asset.endlessStagePartPrefabs, names);
		AddRange(asset.stageBackgrounds, names);
	}

	private static void AddRange(GameObject[] source, HashSet<string> names)
	{
		if (source == null) return;
		foreach (GameObject item in source) AddName(item, names);
	}

	private static void AddName(GameObject item, HashSet<string> names)
	{
		if (item != null) names.Add(item.name);
	}

	private static GameObject FindPrefab(string name)
	{
		foreach (string guid in AssetDatabase.FindAssets($"\"{name}\" t:Prefab"))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (Path.GetFileNameWithoutExtension(path) != name) continue;
			return AssetDatabase.LoadAssetAtPath<GameObject>(path);
		}
		return null;
	}

	// Ripped meshes carry Float16 attributes, which trip a glTFast export assertion.
	// Rebuilding through the managed arrays re-emits every stream as Float32.
	private static void RebuildMeshesAsFloat32(GameObject root)
	{
		foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
		{
			if (filter.sharedMesh != null) filter.sharedMesh = CloneMesh(filter.sharedMesh);
		}
		foreach (SkinnedMeshRenderer skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
		{
			if (skinned.sharedMesh != null) skinned.sharedMesh = CloneMesh(skinned.sharedMesh);
		}
	}

	private static Mesh CloneMesh(Mesh source)
	{
		var mesh = new Mesh { name = source.name, indexFormat = source.indexFormat };
		mesh.vertices = source.vertices;
		if (source.normals.Length > 0) mesh.normals = source.normals;
		if (source.tangents.Length > 0) mesh.tangents = source.tangents;
		if (source.uv.Length > 0) mesh.uv = source.uv;
		if (source.uv2.Length > 0) mesh.uv2 = source.uv2;
		if (source.colors.Length > 0) mesh.colors = source.colors;
		mesh.subMeshCount = source.subMeshCount;
		for (int i = 0; i < source.subMeshCount; i++)
		{
			mesh.SetTriangles(source.GetTriangles(i), i);
		}
		if (source.bindposes.Length > 0)
		{
			mesh.boneWeights = source.boneWeights;
			mesh.bindposes = source.bindposes;
		}
		mesh.RecalculateBounds();
		return mesh;
	}

	// glTFast only allocates its ORM exporter when _METALLICGLOSSMAP is enabled, but it
	// dereferences that exporter whenever the texture slot is filled. Unity ignores the map
	// with the keyword off, so clearing it here matches how the material actually renders.
	private static void SanitizeMaterials(GameObject root)
	{
		foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
		{
			Material[] shared = renderer.sharedMaterials;
			bool changed = false;
			for (int i = 0; i < shared.Length; i++)
			{
				Material source = shared[i];
				if (source == null) continue;
				if (!source.HasProperty("_MetallicGlossMap")) continue;
				if (source.GetTexture("_MetallicGlossMap") == null) continue;
				if (source.IsKeywordEnabled("_METALLICGLOSSMAP")) continue;
				var copy = new Material(source) { name = source.name };
				copy.SetTexture("_MetallicGlossMap", null);
				shared[i] = copy;
				changed = true;
			}
			if (changed) renderer.sharedMaterials = shared;
		}
	}

	private static Type FindType(string fullName)
	{
		foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
		{
			Type found = assembly.GetType(fullName);
			if (found != null) return found;
		}
		return null;
	}

	// Queues continuations so the waiting main thread can run them itself.
	private sealed class PumpContext : SynchronizationContext
	{
		private readonly System.Collections.Concurrent.ConcurrentQueue<KeyValuePair<SendOrPostCallback, object>> queue =
			new System.Collections.Concurrent.ConcurrentQueue<KeyValuePair<SendOrPostCallback, object>>();

		public override void Post(SendOrPostCallback callback, object state)
		{
			queue.Enqueue(new KeyValuePair<SendOrPostCallback, object>(callback, state));
		}

		public override void Send(SendOrPostCallback callback, object state)
		{
			callback(state);
		}

		public bool Drain()
		{
			bool ran = false;
			while (queue.TryDequeue(out KeyValuePair<SendOrPostCallback, object> item))
			{
				item.Key(item.Value);
				ran = true;
			}
			return ran;
		}
	}

	// glTFast.Export is not auto-referenced, so Assembly-CSharp-Editor binds to it by reflection.
	private static bool ExportPrefab(GameObject prefab, string outputPath)
	{
		Type exportType = FindType("GLTFast.Export.GameObjectExport");
		Type settingsType = FindType("GLTFast.Export.ExportSettings");
		Type formatType = FindType("GLTFast.Export.GltfFormat");
		Type conflictType = FindType("GLTFast.Export.FileConflictResolution");
		Type deferType = FindType("GLTFast.UninterruptedDeferAgent");

		if (exportType == null || settingsType == null || formatType == null || conflictType == null)
		{
			Debug.LogError("glTF export: com.unity.cloud.gltfast export types not found.");
			return false;
		}

		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		try
		{
			instance.transform.position = Vector3.zero;
			instance.transform.rotation = Quaternion.identity;
			RebuildMeshesAsFloat32(instance);
			SanitizeMaterials(instance);

			object settings = Activator.CreateInstance(settingsType);
			settingsType.GetProperty("Format").SetValue(settings, Enum.Parse(formatType, "Binary"));
			settingsType.GetProperty("FileConflictResolution").SetValue(settings, Enum.Parse(conflictType, "Overwrite"));

			// The uninterrupted agent keeps the export synchronous so batchmode can block on it.
			object deferAgent = deferType == null ? null : Activator.CreateInstance(deferType);

			ConstructorInfo constructor = exportType.GetConstructors()
				.FirstOrDefault(candidate => candidate.GetParameters().Length == 5);
			if (constructor == null)
			{
				Debug.LogError("glTF export: unexpected GameObjectExport constructor shape.");
				return false;
			}

			object export = constructor.Invoke(new[] { settings, null, null, deferAgent, null });

			MethodInfo addScene = exportType.GetMethod("AddScene", new[] { typeof(GameObject[]), typeof(string) });
			addScene.Invoke(export, new object[] { new[] { instance }, prefab.name });

			MethodInfo save = exportType.GetMethod("SaveToFileAndDispose", new[] { typeof(string), typeof(CancellationToken) });

			// glTFast awaits Task.Yield() and touches main-thread-only mesh APIs. Unity's own
			// context needs an editor tick that cannot run while this call blocks, and detaching
			// it throws "Job control thread mismatch", so pump continuations here instead.
			SynchronizationContext previous = SynchronizationContext.Current;
			var pump = new PumpContext();
			Task<bool> task;
			try
			{
				SynchronizationContext.SetSynchronizationContext(pump);
				task = (Task<bool>)save.Invoke(export, new object[] { outputPath, default(CancellationToken) });
				while (!task.IsCompleted)
				{
					if (!pump.Drain()) Thread.Sleep(1);
				}
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(previous);
			}

			if (task.IsFaulted)
			{
				Debug.LogError($"glTF export faulted for {prefab.name}: {task.Exception?.GetBaseException().Message}");
				return false;
			}

			bool saved = task.Result;
			if (!saved) Debug.LogError($"glTF export failed for {prefab.name}");
			return saved;
		}
		catch (Exception error)
		{
			Debug.LogError($"glTF export failed for {prefab.name}: {error.GetBaseException()}");
			return false;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
		}
	}
}
#endif
