using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

// Records golden replays using Unity's real colliders as ground truth, so the
// Go validator can be tested against actual client physics rather than a model.
public static class GorillaEyeGoldenReplays
{
	private const string ConfigPath = "server/config/sim-v1.json";
	private const string OutputPath = "server/internal/sim/testdata/golden-replays.json";
	private const string PartsAsset = "Assets/MonoBehaviour/StageObjects.asset";
	private const string ScenePath = "Assets/_Flying Gorilla/_Scenes/GamePlay.unity";

	private const int TickRate = 60;
	private const float ObstacleInterval = 14f;
	private const float StartDelay = 40f;

	// Lookahead must exceed one obstacle spacing or the dodge policy commits too late.
	private const int DodgeHorizon = 90;
	private const int DodgeInterval = 2;

	private static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }

	private static int FloorToInt(float value)
	{
		int truncated = (int)value;
		if ((float)truncated > value) truncated--;
		return truncated;
	}

	private static int LevelLength(int level)
	{
		return FloorToInt(Mathf.Clamp01((float)level * 0.05f) * 24f + 6f);
	}

	private static int UseMaxSeedParts(int level, int partsLength)
	{
		float ratio = Mathf.Clamp01((float)level / 36f);
		return Mathf.Clamp(FloorToInt(ratio * ((float)(partsLength + 1) - 4f) + 4f), 0, partsLength - 1);
	}

	private static float LevelModeStartSpeed(int level, float[] table)
	{
		int last = table.Length - 1;
		float a = table[Mathf.Clamp(level / 10, 0, last)];
		float b = table[Mathf.Clamp(level / 10 + 1, 0, last)];
		return Mathf.Lerp(a, b, Mathf.Clamp01((float)(level % 10) * 0.1f));
	}

	private sealed class PosedPart
	{
		public Transform chunk;
		public SwingHammerScript hammer;
		public NobiruScript nobiru;
		public Vector3 nobiruStartLocal;
		public MoveBlock block;
		public bool blockMoved;
	}

	private static List<PosedPart> CollectPosed(List<GameObject> parts)
	{
		var posed = new List<PosedPart>();
		foreach (GameObject part in parts)
		{
			foreach (SwingHammerScript h in part.GetComponentsInChildren<SwingHammerScript>(true))
				posed.Add(new PosedPart { chunk = h.transform, hammer = h });
			foreach (NobiruScript n in part.GetComponentsInChildren<NobiruScript>(true))
				posed.Add(new PosedPart { chunk = n.transform, nobiru = n, nobiruStartLocal = n.Nobiru.localPosition });
			foreach (MoveBlock m in part.GetComponentsInChildren<MoveBlock>(true))
				posed.Add(new PosedPart { chunk = m.transform, block = m });
		}
		return posed;
	}

	// Editor instantiation leaves animated parts at rest, so drive each pose the
	// way the client scripts do, from (chunkZ - playerZ).
	private static void PoseAll(List<PosedPart> posed, float playerZ)
	{
		foreach (PosedPart p in posed)
		{
			float relZ = p.chunk.position.z - playerZ;
			if (p.hammer != null && p.hammer.hammer != null)
			{
				float swing = Mathf.Sin((p.hammer.DirectionOnPlayer / 180f + (relZ * 0.05f + 0.5f)) * Mathf.PI);
				p.hammer.hammer.rotation = Quaternion.Euler(Vector3.forward * (swing * 90f));
			}
			if (p.nobiru != null && p.nobiru.Nobiru != null && relZ < 15f)
			{
				float lift = Mathf.Clamp(15f - Mathf.Abs(relZ), 0f, 4f);
				p.nobiru.Nobiru.position = p.chunk.position + p.nobiruStartLocal + Vector3.up * lift;
			}
			// DOMove is instant at this granularity; the tween window is modelled server side.
			if (p.block != null && p.block.block != null && !p.blockMoved && relZ < 15f)
			{
				p.block.block.position = p.chunk.position + p.block.block.up * 2f;
				p.blockMoved = true;
			}
		}
		Physics.SyncTransforms();
	}

	private sealed class SimEnv
	{
		public float cameraZ;
		public Bounds pb;
		public Vector3 halfExtents;
		public StagePartsAsset asset;
		public int partsLength;
		public GameObject player;
		public Collider[] playerColliders;
	}

	private sealed class RunResult
	{
		public List<int> inputs = new List<int>();
		public int ticks;
		public bool alive = true;
		public bool cleared;
		public float posX;
		public float posZ;
	}

	private static readonly float[] SpeedTable = { 25f, 30f, 25f, 30f, 40f, 60f };

	private static SimEnv LoadEnv()
	{
		var env = new SimEnv();
		var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			CameraController cc = root.GetComponentInChildren<CameraController>(true);
			if (cc != null) env.cameraZ = cc.transform.position.z;
		}
		EditorSceneManager.CloseScene(scene, true);

		GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/Player Gorilla.prefab");
		GameObject probe = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
		probe.transform.position = Vector3.zero;
		probe.transform.rotation = Quaternion.identity;
		Bounds pb = new Bounds(Vector3.zero, Vector3.zero);
		bool first = true;
		foreach (Collider c in probe.GetComponentsInChildren<Collider>(true))
		{
			if (first) { pb = c.bounds; first = false; }
			else pb.Encapsulate(c.bounds);
		}
		Object.DestroyImmediate(probe);
		env.pb = pb;
		env.halfExtents = new Vector3(pb.size.x * 0.5f, pb.size.y * 0.5f, pb.size.z * 0.5f);
		env.player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
		env.playerColliders = env.player.GetComponentsInChildren<Collider>(true);
		env.asset = AssetDatabase.LoadAssetAtPath<StagePartsAsset>(PartsAsset);
		env.partsLength = env.asset.seedStageRandomPartPrefabs.Length;
		return env;
	}

	private static List<GameObject> BuildLevel(SimEnv env, ulong seed, int level, out float goalZ, out float speed)
	{
		var random = new FgRandom(seed);
		random.Range(0, env.asset.stageBackgrounds.Length);
		random.Range(0, 9);

		int length = LevelLength(level);
		int useMax = UseMaxSeedParts(level, env.partsLength);
		speed = Mathf.Clamp(LevelModeStartSpeed(level, SpeedTable), 0f, 50f);
		float step = ObstacleInterval * Mathf.Clamp(speed / 50f, 1f, 10f);

		var spawned = new List<GameObject>();
		float head = env.cameraZ + StartDelay;
		goalZ = head;
		for (int progress = 0; progress <= length; progress++)
		{
			if (progress < length)
			{
				int pick = Mathf.Clamp(random.Range(0, useMax + 1), 0, env.partsLength - 1);
				GameObject part = (GameObject)PrefabUtility.InstantiatePrefab(env.asset.seedStageRandomPartPrefabs[pick]);
				part.transform.position = new Vector3(0f, 0f, head);
				spawned.Add(part);
			}
			else goalZ = head;
			head += step;
		}
		Physics.SyncTransforms();
		return spawned;
	}

	// PlayerCollision fires per collider, so a merged bounds box is far wider than
	// the real gorilla and kills runs the game allows.
	private static bool Blocked(SimEnv env, float posX, float posZ)
	{
		env.player.transform.position = new Vector3(posX, 1f, posZ);
		Physics.SyncTransforms();
		foreach (Collider c in env.playerColliders)
		{
			if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
			foreach (Collider hit in Physics.OverlapBox(c.bounds.center, c.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
				if (hit.GetComponent<Obstacle>() != null) return true;
		}
		return false;
	}

	private static float StepX(float posX, sbyte input, float rate, float dt)
	{
		float targetX = (input / 100f) * 2f;
		if (posX > targetX) { posX += rate * dt * -0.7f; if (posX < targetX) posX = targetX; }
		else if (posX < targetX) { posX += rate * dt * 0.7f; if (posX > targetX) posX = targetX; }
		return posX;
	}

	private static RunResult Simulate(SimEnv env, List<PosedPart> posed, float speed, float goalZ, System.Func<float, float, int, sbyte> policy)
	{
		foreach (PosedPart p in posed) p.blockMoved = false;
		var r = new RunResult();
		float posX = 0f;
		float posZ = env.cameraZ - 3f;
		float dt = 1f / TickRate;
		float rate = Mathf.Clamp(ObstacleInterval * speed / 14f, 25f, 50f);
		int maxTicks = 60 * 120;

		while (r.alive && !r.cleared && r.ticks < maxTicks)
		{
			sbyte input = policy(posX, posZ, r.ticks);
			r.inputs.Add(input);
			posX = StepX(posX, input, rate, dt);
			posZ += ObstacleInterval * (speed * dt) / 14f;
			r.ticks++;

			PoseAll(posed, posZ);
			if (Blocked(env, posX, posZ)) r.alive = false;
			else if (posZ >= goalZ) r.cleared = true;
		}
		r.posX = posX;
		r.posZ = posZ;
		return r;
	}

	// MoveBlock latches on first trigger, so speculative rollouts must restore it.
	private static void SaveBlocks(List<PosedPart> posed, Vector3[] pos, bool[] moved)
	{
		for (int i = 0; i < posed.Count; i++)
		{
			moved[i] = posed[i].blockMoved;
			if (posed[i].block != null && posed[i].block.block != null) pos[i] = posed[i].block.block.position;
		}
	}

	private static void RestoreBlocks(List<PosedPart> posed, Vector3[] pos, bool[] moved)
	{
		for (int i = 0; i < posed.Count; i++)
		{
			posed[i].blockMoved = moved[i];
			if (posed[i].block != null && posed[i].block.block != null) posed[i].block.block.position = pos[i];
		}
		Physics.SyncTransforms();
	}

	private static int Rollout(SimEnv env, List<PosedPart> posed, float posX, float posZ, float speed, float goalZ, sbyte input, int horizon)
	{
		float dt = 1f / TickRate;
		float rate = Mathf.Clamp(ObstacleInterval * speed / 14f, 25f, 50f);
		for (int i = 0; i < horizon; i++)
		{
			posX = StepX(posX, input, rate, dt);
			posZ += ObstacleInterval * (speed * dt) / 14f;
			PoseAll(posed, posZ);
			if (Blocked(env, posX, posZ)) return i;
			if (posZ >= goalZ) return horizon;
		}
		return horizon;
	}

	private static sbyte ChooseLane(SimEnv env, List<PosedPart> posed, float posX, float posZ, float speed, float goalZ, Vector3[] pos, bool[] moved)
	{
		sbyte best = 0;
		int bestSurvival = -1;
		float bestCost = float.MaxValue;
		for (int cand = -100; cand <= 100; cand += 25)
		{
			SaveBlocks(posed, pos, moved);
			int survived = Rollout(env, posed, posX, posZ, speed, goalZ, (sbyte)cand, DodgeHorizon);
			RestoreBlocks(posed, pos, moved);
			float cost = Mathf.Abs((cand / 100f) * 2f - posX);
			if (survived > bestSurvival || (survived == bestSurvival && cost < bestCost))
			{
				bestSurvival = survived;
				bestCost = cost;
				best = (sbyte)cand;
			}
		}
		return best;
	}

	private static RunResult SimulateDodge(SimEnv env, List<PosedPart> posed, float speed, float goalZ)
	{
		var pos = new Vector3[posed.Count];
		var moved = new bool[posed.Count];
		sbyte held = 0;
		return Simulate(env, posed, speed, goalZ, (x, z, t) =>
		{
			if (t % DodgeInterval == 0) held = ChooseLane(env, posed, x, z, speed, goalZ, pos, moved);
			return held;
		});
	}

	[MenuItem("Tools/Flying Gorilla/Dump Level 1 Colliders")]
	public static void DumpLevelOneColliders()
	{
		File.WriteAllText("/tmp/fg-dumpcolliders.txt", DumpColliders(1UL * 0x9E3779B97F4A7C15UL, 1));
		Debug.Log("Wrote /tmp/fg-dumpcolliders.txt");
	}

	// Runs the dodge policy against real client physics for the first 100 levels.
	// If Unity itself cannot clear a level, the fault is level generation, not the
	// server hull.
	[MenuItem("Tools/Flying Gorilla/Clear First 100 Levels")]
	public static void ClearFirstLevels()
	{
		SimEnv env = LoadEnv();
		var sb = new StringBuilder();
		int failed = 0;
		for (int level = 1; level <= 100; level++)
		{
			ulong seed = (ulong)level * 0x9E3779B97F4A7C15UL;
			float goalZ, speed;
			List<GameObject> spawned = BuildLevel(env, seed, level, out goalZ, out speed);
			List<PosedPart> posed = CollectPosed(spawned);
			RunResult r = SimulateDodge(env, posed, speed, goalZ);
			if (!r.cleared) failed++;
			sb.AppendFormat(CultureInfo.InvariantCulture,
				"UNITYCLEAR level={0} cleared={1} alive={2} ticks={3} posX={4} posZ={5} goalZ={6}\n",
				level, r.cleared, r.alive, r.ticks, F(r.posX), F(r.posZ), F(goalZ));
			foreach (GameObject part in spawned) Object.DestroyImmediate(part);
		}
		sb.AppendFormat("UNITYCLEAR summary failed={0} of 100\n", failed);
		File.WriteAllText("/tmp/fg-unityclear.txt", sb.ToString());
		Debug.Log("Wrote /tmp/fg-unityclear.txt failed=" + failed);
	}

	// Dumps every seed part's obstacle colliders as part-local AABBs so the server
	// band geometry can be generated from real colliders instead of hand authoring.
	[MenuItem("Tools/Flying Gorilla/Export Seed Part Bands")]
	public static void ExportSeedPartBands()
	{
		SimEnv env = LoadEnv();
		var sb = new StringBuilder();
		for (int i = 0; i < env.partsLength; i++)
		{
			GameObject prefab = env.asset.seedStageRandomPartPrefabs[i];
			GameObject part = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
			part.transform.position = Vector3.zero;
			part.transform.rotation = Quaternion.identity;
			Physics.SyncTransforms();

			int band = 0;
			foreach (Collider c in part.GetComponentsInChildren<Collider>(true))
			{
				if (c.GetComponent<Obstacle>() == null) continue;
				// A capsule's AABB has lethal corners that do not exist in Unity. Until
				// the wire format carries rounded shapes, omit it: the server may miss a
				// client death, but it must never kill a run Unity still considers alive.
				if (c is CapsuleCollider) continue;
				string motion = "";
				if (c.GetComponentInParent<SwingHammerScript>() != null) motion = "hammer";
				else if (c.GetComponentInParent<NobiruScript>() != null) motion = "nobiru";
				else if (c.GetComponentInParent<MoveBlock>() != null) motion = "moveblock";
				Bounds b = c.bounds;
				sb.AppendFormat(CultureInfo.InvariantCulture,
					"SEEDBAND part={0} id={1} band={2} active={3} enabled={4} x=[{5},{6}] y=[{7},{8}] z=[{9},{10}] motion={11}\n",
					i, prefab.name, band, c.gameObject.activeInHierarchy, c.enabled,
					F(b.min.x), F(b.max.x), F(b.min.y), F(b.max.y), F(b.min.z), F(b.max.z),
					motion == "" ? "none" : motion);
				band++;
			}
			sb.AppendFormat("SEEDPART part={0} id={1} bands={2}\n", i, prefab.name, band);
			Object.DestroyImmediate(part);
		}
		File.WriteAllText("/tmp/fg-seedbands.txt", sb.ToString());
		Debug.Log("Wrote /tmp/fg-seedbands.txt");
	}

	// Ground truth for lane passability: move the real prefab and test each of its
	// own colliders, the way PlayerCollision does, instead of one merged bounds.
	[MenuItem("Tools/Flying Gorilla/Scan Lane Occupancy")]
	public static void ScanLanes()
	{
		SimEnv env = LoadEnv();
		GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/Player Gorilla.prefab");
		GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
		var cols = new List<Collider>();
		foreach (Collider c in player.GetComponentsInChildren<Collider>(true))
			cols.Add(c);

		var sb = new StringBuilder();
		sb.AppendFormat("HULLSCAN merged center={0} size={1} colliders={2}\n", env.pb.center, env.pb.size, cols.Count);
		foreach (Collider c in cols)
			sb.AppendFormat("HULLSCAN collider={0} active={1} enabled={2} trigger={3} bounds={4}\n",
				c.name, c.gameObject.activeInHierarchy, c.enabled, c.isTrigger, c.bounds);

		for (int level = 1; level <= 2; level++)
		{
			float goalZ, speed;
			List<GameObject> spawned = BuildLevel(env, (ulong)level * 0x9E3779B97F4A7C15UL, level, out goalZ, out speed);
			List<PosedPart> posed = CollectPosed(spawned);
			foreach (GameObject go in spawned)
			{
				float z = go.transform.position.z;
				PoseAll(posed, z);
				sb.AppendFormat(CultureInfo.InvariantCulture, "LANESCAN level={0} part={1} z={2} free=", level, go.name, F(z));
				string blockers = "";
				for (float x = -2f; x <= 2.0001f; x += 0.25f)
				{
					player.transform.position = new Vector3(x, 1f, z);
					Physics.SyncTransforms();
					string who = null;
					foreach (Collider c in cols)
					{
						if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
						foreach (Collider o in Physics.OverlapBox(c.bounds.center, c.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
						{
							if (o.GetComponent<Obstacle>() == null) continue;
							who = c.name;
							break;
						}
						if (who != null) break;
					}
					sb.Append(who == null ? '.' : '#');
					if (who != null && blockers.IndexOf(who) < 0) blockers += who + " ";
				}
				sb.AppendFormat(" blockers={0}\n", blockers);
			}
			foreach (GameObject go in spawned) Object.DestroyImmediate(go);
		}
		Object.DestroyImmediate(player);
		Debug.Log(sb.ToString());
	}

	public static string DumpColliders(ulong seed, int level)
	{
		var sb = new StringBuilder();
		GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/Player Gorilla.prefab");
		GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
		int playerLayer = -1;
		foreach (Collider c in player.GetComponentsInChildren<Collider>(true))
		{
			playerLayer = c.gameObject.layer;
			sb.AppendFormat("PLAYER collider={0} isTrigger={1} layer={2}({3}) rb={4}\n",
				c.name, c.isTrigger, playerLayer, LayerMask.LayerToName(playerLayer),
				c.attachedRigidbody != null);
		}
		sb.AppendFormat("PlayerCollision present={0}\n", player.GetComponentInChildren<PlayerCollision>(true) != null);
		Object.DestroyImmediate(player);

		SimEnv env = LoadEnv();
		float goalZ, speed;
		List<GameObject> spawned = BuildLevel(env, seed, level, out goalZ, out speed);
		int shown = 0;
		foreach (GameObject part in spawned)
		{
			foreach (Collider c in part.GetComponentsInChildren<Collider>(true))
			{
				bool direct = c.GetComponent<StageObject>() != null;
				bool parent = c.GetComponentInParent<StageObject>() != null;
				if (!direct && !parent) continue;
				if (shown++ >= 25) break;
				sb.AppendFormat("OBJ={0} isTrigger={1} layer={2}({3}) direct={4} parent={5} ignore={6}\n",
					c.name, c.isTrigger, c.gameObject.layer, LayerMask.LayerToName(c.gameObject.layer),
					direct, parent,
					playerLayer >= 0 && Physics.GetIgnoreLayerCollision(playerLayer, c.gameObject.layer));
			}
		}
		foreach (GameObject go in spawned) Object.DestroyImmediate(go);
		return sb.ToString();
	}

	public static string ScanDeath(ulong seed, int level)
	{
		SimEnv env = LoadEnv();
		float goalZ, speed;
		List<GameObject> spawned = BuildLevel(env, seed, level, out goalZ, out speed);
		List<PosedPart> posed = CollectPosed(spawned);
		RunResult r = SimulateDodge(env, posed, speed, goalZ);

		var sb = new StringBuilder();
		sb.AppendFormat(CultureInfo.InvariantCulture, "ticks={0} cleared={1} posX={2} posZ={3} goalZ={4}\n",
			r.ticks, r.cleared, F(r.posX), F(r.posZ), F(goalZ));

		PoseAll(posed, r.posZ);
		Vector3 center = new Vector3(r.posX, 1f + env.pb.center.y, r.posZ + env.pb.center.z);
		foreach (Collider hit in Physics.OverlapBox(center, env.halfExtents, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
		{
			Obstacle o = hit.GetComponent<Obstacle>();
			if (o != null) sb.AppendFormat("killer={0} trigger={1}\n", hit.name, hit.isTrigger);
		}

		// Walk the lateral band at the death plane and a few planes before it.
		foreach (float back in new[] { 0f, 2f, 5f, 10f })
		{
			float z = r.posZ - back;
			PoseAll(posed, z);
			sb.AppendFormat(CultureInfo.InvariantCulture, "z={0} free=", F(z));
			for (float x = -2f; x <= 2.0001f; x += 0.25f)
				sb.Append(Blocked(env, x, z) ? '#' : '.');
			sb.Append('\n');
		}

		foreach (GameObject go in spawned) Object.DestroyImmediate(go);
		return sb.ToString();
	}

	public static string ProbeConstant(ulong seed, int level, int input)
	{
		SimEnv env = LoadEnv();
		float goalZ, speed;
		List<GameObject> spawned = BuildLevel(env, seed, level, out goalZ, out speed);
		List<PosedPart> posed = CollectPosed(spawned);
		RunResult r = Simulate(env, posed, speed, goalZ, (x, z, t) => (sbyte)input);
		foreach (GameObject go in spawned) Object.DestroyImmediate(go);
		return string.Format(CultureInfo.InvariantCulture,
			"input={0} ticks={1} alive={2} cleared={3} posZ={4} goalZ={5}",
			input, r.ticks, r.alive, r.cleared, F(r.posZ), F(goalZ));
	}

	[MenuItem("Tools/Flying Gorilla/Record GorillaEye Golden Replays")]
	public static void Record()
	{
		RecordReplays(new[] { 1, 3, 7, 12, 20, 35 }, new ulong[] { 0x1111, 0x2222, 0x3333 });
	}

	public static string RecordReplays(int[] levels, ulong[] seeds)
	{
		SimEnv env = LoadEnv();

		var json = new StringBuilder();
		json.Append("{\n  \"replays\": [\n");
		bool firstReplay = true;
		int total = 0;

		foreach (int level in levels)
		{
			foreach (ulong seed in seeds)
			{
				float goalZ, speed;
				List<GameObject> spawned = BuildLevel(env, seed, level, out goalZ, out speed);
				List<PosedPart> posed = CollectPosed(spawned);

				foreach (string policy in new[] { "hold_right", "dodge" })
				{
					RunResult r = policy == "dodge"
						? SimulateDodge(env, posed, speed, goalZ)
						: Simulate(env, posed, speed, goalZ, (x, z, t) => (sbyte)100);

					var encoded = new StringBuilder();
					for (int k = 0; k < r.inputs.Count; k++)
					{
						if (k > 0) encoded.Append(',');
						encoded.Append(r.inputs[k]);
					}

					if (!firstReplay) json.Append(",\n");
					firstReplay = false;
					json.Append("    {\"seed\": \"").Append(seed.ToString(CultureInfo.InvariantCulture))
						.Append("\", \"level\": ").Append(level)
						.Append(", \"policy\": \"").Append(policy)
						.Append("\", \"ticks\": ").Append(r.ticks)
						.Append(", \"alive\": ").Append(r.alive ? "true" : "false")
						.Append(", \"cleared\": ").Append(r.cleared ? "true" : "false")
						.Append(", \"pos_x\": ").Append(F(r.posX))
						.Append(", \"pos_z\": ").Append(F(r.posZ))
						.Append(", \"inputs\": \"").Append(encoded.ToString())
						.Append("\"}");
					total++;
				}

				foreach (GameObject go in spawned) Object.DestroyImmediate(go);
			}
		}

		json.Append("\n  ]\n}\n");

		string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputPath));
		Directory.CreateDirectory(Path.GetDirectoryName(full));
		File.WriteAllText(full, json.ToString());
		Debug.Log("Recorded " + total + " golden replays to " + full);
		return full;
	}
}
