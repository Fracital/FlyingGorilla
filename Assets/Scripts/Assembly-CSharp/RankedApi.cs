using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public sealed partial class RankedApi : MonoBehaviour
{
	private const string InstallNameKey = "FlyingGorilla.InstallName";
	[Serializable] public sealed class Player { public string id; public string display_name; public int cleared_level; public int player_rank; public int endless_best; public int slot_machine_level; public int chest_progress; }
	[Serializable] public sealed class Entry { public string player_id; public string display_name; public int score; public int position; }
	[Serializable] public sealed class ConfigValue { public string key; public string value; }
	[Serializable] public sealed class WalletValue { public double @base; public long k_power; }
	[Serializable] public sealed class Wallet { public WalletValue gold; public WalletValue diamond; public WalletValue banana; }
	[Serializable] public sealed class SkinItem { public string kind; public int item_id; public int level; public int candy; }
	[Serializable] public sealed class SkinState { public int selected_skin_id; public int selected_wing_id; public WalletValue gatcha_cost; public SkinItem[] owned; }
	[Serializable] public sealed class GatchaResult { public bool is_new; public int item_type; public int item_id; }
	[Serializable] public sealed class GatchaResponse { public GatchaResult[] results; public SkinState skins; public Wallet wallet; public ApiError error; }
	[Serializable] public sealed class SkinUpgradeResponse { public bool success; public int old_level; public int new_level; public SkinState skins; public ApiError error; }
	[Serializable] public sealed class SlotSpinResponse { public int[] reels; public int win_count; public string payout_type; public WalletValue payout; public int jackpot_remaining; public Wallet wallet; public ApiError error; }
	[Serializable] public sealed class InventoryItem { public string item_id; public string instance_id; public int remaining_uses; }
	[Serializable] private sealed class ConsumeRequest { public string instance_id; public string idempotency_key; }
	[Serializable] private sealed class OpenRequest { public string instance_id; public string key_instance_id; public string idempotency_key; }
	[Serializable] private sealed class GatchaRequest { public int count; public string idempotency_key; }
	[Serializable] private sealed class SkinUpgradeRequest { public int item_id; public string idempotency_key; }
	[Serializable] private sealed class SlotSpinRequest { public int grade; public string idempotency_key; }
	[Serializable] public sealed class Response { public string token; public Player player; public Wallet wallet; public SkinState skins; public InventoryItem earned_chest; public Entry[] entries; public Entry entry; public ApiError error; public ConfigValue[] values; public string source; public InventoryItem[] inventory; public InventoryItem consumed; public InventoryItem container; public InventoryItem key; public InventoryItem[] granted_items; public string revision; }
	[Serializable] public sealed class ApiError { public string code; public string message; }
	[Serializable] private sealed class Registration { public string display_name; public string registration_key; }
	[Serializable] private sealed class Rename { public string display_name; }
	[Serializable] private sealed class LevelRequest { public int level; }
	[Serializable] private sealed class EndlessRequest { public int score; public string idempotency_key; }
		[Serializable] private sealed class SlotRequest { public int level; }
	[Serializable] private sealed class SavedState
	{
		public string registration_key;
		public string registration_name;
		public bool registration_name_saved;
		public string token;
		public int pending_level;
		public int pending_endless_score;
		public string pending_endless_key;
		public bool pending_inventory_refresh;
		public int pending_slot_level;
		public ConsumeRequest pending_consume;
		public OpenRequest pending_open;
		public GatchaRequest pending_gatcha;
		public SkinUpgradeRequest pending_skin_upgrade;
		public SlotSpinRequest pending_slot_spin;
		// Account system. registration_key doubles as the device key.
		public string access_token;
		public string refresh_token;
		public string account_id;
		public string account_created_at;
		public string username;
		public bool is_anonymous = true;
		// Last level the server acknowledged; the menu shows this, never a local guess.
		public int server_cleared_level = -1;
		public List<PendingSegment> pending_segments = new List<PendingSegment>();
	}

	private static RankedApi instance;
	private sealed class Job { public IEnumerator routine; public Action<string> failed; }
	private readonly Queue<Job> jobs = new Queue<Job>();
	private bool draining;
	private SavedState saved;
	private string storageKey;
	private string endpoint;
	private string endpointV2;
	private string error;
	private long status;
	private Response response;
	private int accountGeneration;
	public Player CurrentPlayer { get; private set; }

	public static RankedApi Instance
	{
		get
		{
			if (!instance)
			{
				GameObject host = new GameObject("Ranked API");
				DontDestroyOnLoad(host);
				instance = host.AddComponent<RankedApi>();
				instance.Initialize();
			}
			return instance;
		}
	}

	private void Initialize()
	{
#if UNITY_EDITOR
		endpoint = UnityEditor.EditorPrefs.GetString("FlyingGorilla.RankedApiUrl", "https://pages.eli.gift/fg/api/v1").TrimEnd('/');
#elif UNITY_WEBGL
		Uri origin;
		endpoint = Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out origin)
			&& (origin.Scheme == "http" || origin.Scheme == "https")
			? origin.GetLeftPart(UriPartial.Authority) + "/fg/api/v1" : "https://pages.eli.gift/fg/api/v1";
#else
		endpoint = "https://pages.eli.gift/fg/api/v1";
#endif
		// Legacy bbolt routes stay on /v1; the account and run system lives on /v2.
		endpointV2 = endpoint.EndsWith("/v1") ? endpoint.Substring(0, endpoint.Length - 3) + "/v2" : endpoint + "/v2";
		storageKey = "RankedApi.v1." + Convert.ToBase64String(Encoding.UTF8.GetBytes(endpoint));
		try { saved = JsonUtility.FromJson<SavedState>(PlayerPrefs.GetString(storageKey, "{}")); }
		catch (Exception) { saved = null; }
		if (saved == null) saved = new SavedState();
		string installName = InstallName();
		if (!saved.is_anonymous && !string.IsNullOrEmpty(saved.registration_name)) installName = saved.registration_name;
		if (string.IsNullOrEmpty(Settings.PlayerName) || (saved.is_anonymous && Settings.PlayerName == "Gorilla"))
		{
			Settings.PlayerName = installName;
			Settings.FinishSetting();
		}
		if (saved.pending_segments == null) saved.pending_segments = new List<PendingSegment>();
		if (saved.pending_consume != null && string.IsNullOrEmpty(saved.pending_consume.idempotency_key)) saved.pending_consume = null;
		if (saved.pending_open != null && string.IsNullOrEmpty(saved.pending_open.idempotency_key)) saved.pending_open = null;
		if (saved.pending_gatcha != null && (saved.pending_gatcha.count < 1 || string.IsNullOrEmpty(saved.pending_gatcha.idempotency_key))) saved.pending_gatcha = null;
		if (saved.pending_skin_upgrade != null && string.IsNullOrEmpty(saved.pending_skin_upgrade.idempotency_key)) saved.pending_skin_upgrade = null;
		if (saved.pending_slot_spin != null && (saved.pending_slot_spin.grade < 0 || string.IsNullOrEmpty(saved.pending_slot_spin.idempotency_key))) saved.pending_slot_spin = null;
		if (string.IsNullOrEmpty(saved.pending_endless_key)) saved.pending_endless_score = 0;
	}

	private static string Secret()
	{
		byte[] bytes = new byte[32];
		using (RandomNumberGenerator generator = RandomNumberGenerator.Create()) generator.GetBytes(bytes);
		return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
	}

	private string InstallName()
	{
		string installName = PlayerPrefs.GetString(InstallNameKey, string.Empty).Trim();
		if (!IsInstallName(installName))
		{
			uint randomValue = Convert.ToUInt32(Secret().Substring(0, 8), 16);
			installName = "Gorilla" + (randomValue % 10000u).ToString("D4");
			PlayerPrefs.SetString(InstallNameKey, installName);
			PlayerPrefs.Save();
		}
		return installName;
	}

	private static bool IsInstallName(string value)
	{
		if (string.IsNullOrEmpty(value) || value.Length != 11 || !value.StartsWith("Gorilla", StringComparison.Ordinal)) return false;
		for (int index = 7; index < value.Length; index++)
			if (value[index] < '0' || value[index] > '9') return false;
		return true;
	}

	private void Save()
	{
		PlayerPrefs.SetString(storageKey, JsonUtility.ToJson(saved));
		PlayerPrefs.Save();
	}

	private void Enqueue(IEnumerator job, Action<string> failed = null)
	{
		jobs.Enqueue(new Job { routine = job, failed = failed });
		if (!draining) { draining = true; StartCoroutine(Drain()); }
	}

	private IEnumerator Drain()
	{
		while (jobs.Count > 0)
		{
			Job job = jobs.Dequeue();
			Stack<IEnumerator> stack = new Stack<IEnumerator>();
			stack.Push(job.routine);
			while (stack.Count > 0)
			{
				IEnumerator current = stack.Peek();
				bool moved;
				try { moved = current.MoveNext(); }
				catch (Exception exception)
				{
					Debug.LogWarning("Ranked client operation failed: " + exception);
					error = "Ranked client unavailable";
					while (stack.Count > 0)
					{
						try { (stack.Pop() as IDisposable)?.Dispose(); }
						catch (Exception) { }
					}
					try { job.failed?.Invoke(error); }
					catch (Exception callbackException) { Debug.LogWarning("Ranked failure callback unavailable: " + callbackException); }
					break;
				}
				if (!moved) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
				IEnumerator nested = current.Current as IEnumerator;
				if (nested != null) stack.Push(nested);
				else yield return current.Current;
			}
		}
		draining = false;
	}

	private IEnumerator Request(string method, string path, object body = null, bool authenticated = true)
	{
		error = null;
		response = null;
		status = 0;
		UnityWebRequest request = null;
		UnityWebRequestAsyncOperation operation = null;
		try
		{
			request = new UnityWebRequest(endpoint + path, method);
			request.downloadHandler = new DownloadHandlerBuffer();
			request.timeout = 15;
			request.redirectLimit = 0;
			if (body != null)
			{
				request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body is string ? (string)body : JsonUtility.ToJson(body)));
				request.SetRequestHeader("Content-Type", "application/json");
			}
			if (authenticated) request.SetRequestHeader("Authorization", "Bearer " + saved.token);
			operation = request.SendWebRequest();
		}
		catch (Exception) { error = "Cannot connect to ranked service"; }
		if (operation != null) yield return operation;
		if (request == null) yield break;
		using (request)
		{
			if (error != null) yield break;
			status = request.responseCode;
			try { response = ParseResponse(request.downloadHandler.text); }
			catch (Exception) { response = null; }
			if (request.result != UnityWebRequest.Result.Success || status < 200 || status >= 300)
				error = response?.error?.message ?? "Ranked service unavailable";
			else if (response == null || response.error != null)
				error = response?.error?.message ?? "Invalid ranked service response";
		}
	}

	// The server rejects an empty display_name with 400, so a fresh install must be
	// given a name before it can register or rename.
	private string LocalName()
	{
		string current = (Settings.PlayerName ?? "").Trim();
		if (current.Length > 0 && current != "Gorilla") return current;
		current = InstallName();
		Settings.PlayerName = current;
		Settings.FinishSetting();
		return current;
	}

	public static Response ParseResponse(string json)
	{
		Response parsed = JsonUtility.FromJson<Response>(json);
		if (parsed == null) return null;
		if (parsed.player != null && string.IsNullOrEmpty(parsed.player.id)) parsed.player = null;
		if (parsed.earned_chest != null && string.IsNullOrEmpty(parsed.earned_chest.instance_id)) parsed.earned_chest = null;
		if (parsed.entry != null && string.IsNullOrEmpty(parsed.entry.player_id)) parsed.entry = null;
		if (parsed.consumed != null && string.IsNullOrEmpty(parsed.consumed.instance_id)) parsed.consumed = null;
		if (parsed.container != null && string.IsNullOrEmpty(parsed.container.instance_id)) parsed.container = null;
		if (parsed.key != null && string.IsNullOrEmpty(parsed.key.instance_id)) parsed.key = null;
		if (parsed.error != null && string.IsNullOrEmpty(parsed.error.code) && string.IsNullOrEmpty(parsed.error.message)) parsed.error = null;
		if (parsed.key != null && string.IsNullOrEmpty(parsed.key.instance_id)) parsed.key = null;
		return parsed;
	}

	private IEnumerator Authenticate()
	{
		error = null;
		bool hadToken = !string.IsNullOrEmpty(saved.token);
		if (!hadToken)
		{
			yield return Register(false);
			if (error != null) yield break;
			saved.token = response.token;
			Save();
		}
		yield return RefreshPlayer();
		if (error == null || status != 401) yield break;
		if (hadToken)
		{
			yield return Register(true);
			if (error == null)
			{
				string originalToken = saved.token;
				saved.token = response.token;
				yield return RefreshPlayer();
				if (error == null) Save();
				else saved.token = originalToken;
			}
		}
		if (error != null) error = AuthFailure(error);
	}

	private static string AuthFailure(string reason)
	{
		if (reason != null && reason.StartsWith("Ranked authentication failed;", StringComparison.Ordinal)) return reason;
		return "Ranked authentication failed; play unranked and contact the server operator to restore account access. Do not clear local storage; credentials and pending runs are preserved. " + reason;
	}

	private IEnumerator Register(bool recoveryOnly)
	{
		error = null;
		if (!recoveryOnly && string.IsNullOrEmpty(saved.registration_key) && string.IsNullOrEmpty(saved.token))
		{
			try
			{
				saved.registration_key = Secret();
				saved.registration_name = LocalName();
				saved.registration_name_saved = true;
			}
			catch (Exception) { error = "Secure account creation unavailable"; yield break; }
		}
		if (string.IsNullOrEmpty(saved.registration_key) || !saved.registration_name_saved)
		{
			error = AuthFailure("Original registration key/name unavailable; legacy names cannot be inferred safely.");
			yield break;
		}
		Save();
		yield return Request("POST", recoveryOnly ? "/players/recover" : "/players", new Registration
		{
			display_name = saved.registration_name,
			registration_key = saved.registration_key
		}, false);
		if (error != null) yield break;
		if (string.IsNullOrEmpty(response.token) || response.player == null) error = "Invalid account response";
	}

	private IEnumerator SyncName()
	{
		if (error != null) yield break;
		if (!string.Equals(CurrentPlayer.display_name, LocalName(), StringComparison.Ordinal))
		{
			yield return Request("PATCH", "/me", new Rename { display_name = LocalName() });
			if (error != null) yield break;
			if (response.player == null) { error = "Invalid player response"; yield break; }
			CurrentPlayer = response.player;
		}
	}

	private IEnumerator RefreshPlayer()
	{
		yield return Request("GET", "/me");
		if (error != null) yield break;
		if (response.player == null) { error = "Invalid player response"; yield break; }
		CurrentPlayer = response.player;
		Inventory.PlayerRank = CurrentPlayer.player_rank;
	}

	private IEnumerator Recover()
	{
		// Level, endless, and slot stats all go through the account chain; the
		// legacy /stats/* routes write to a store nothing reads any more.
		yield return RefreshPlayer();
		if (error != null) yield break;
		if (saved.pending_inventory_refresh)
		{
			yield return Request("GET", "/inventory");
			if (error != null) yield break;
			if (response.inventory == null) { error = "Invalid inventory response"; yield break; }
			PlayFabInventory.ApplyInventorySnapshot(response.inventory);
			saved.pending_inventory_refresh = false;
			Save();
			PlayFabInventory.OnInventoryUpdated.Invoke();
		}
	}

	private void NoteEarnedChest()
	{
		if (response.earned_chest == null || response.earned_chest.item_id != "chest_0"
			|| response.earned_chest.remaining_uses != 1 || string.IsNullOrEmpty(response.earned_chest.instance_id)) return;
		saved.pending_inventory_refresh = true;
		if (Application.isPlaying) PopupUI.ShowToast("Chest earned");
	}

	private bool DefinitiveRejection()
	{
		return response?.error != null && (status == 400 || status == 403 || status == 404 || status == 409 || status == 410);
	}

	public void Connect(Action<string> callback) { Enqueue(ConnectJob(callback), callback); }
	private IEnumerator ConnectJob(Action<string> callback)
	{
		yield return Authenticate();
		if (error == null) yield return Recover();
		if (error == null) yield return SyncName();
		// The menu level comes from the account system, so resolve it even when the
		// legacy ranked chain failed.
		string legacyError = error;
		error = null;
		yield return EnsureAccountJob();
		if (error == null) yield return SubmitPendingLevel();
		if (error == null) yield return SubmitPendingEndless();
		if (error == null) yield return SubmitPendingSlot();
		if (error == null) yield return RefreshProgress();
		// The legacy bbolt chain is no longer required to sign in; surfacing its
		// failure here reported a working session as a failed login.
		if (legacyError != null) Debug.LogWarning("Legacy ranked chain unavailable: " + legacyError);
		callback?.Invoke(error);
	}

	public void UpdateName(Action<string> callback) { Connect(callback); }

	public void FetchConfig(Action<string> callback) { Enqueue(ConfigJob(callback), callback); }

	public void GetInventory(Action<InventoryItem[], string> callback) { Enqueue(InventoryJob(callback), failure => callback(null, failure)); }
	private IEnumerator InventoryJob(Action<InventoryItem[], string> callback)
	{
		yield return EnsureAccountJob();
		string payload = null;
		if (error == null) yield return AccountRequest("GET", "/inventory", null, true, text => payload = text);
		if (error == null)
		{
			response = ParseResponse(payload);
			if (response?.inventory == null) error = "Invalid inventory response";
		}
		callback(error == null ? response.inventory : null, error);
	}

	public void ConsumeItem(string instanceId, Action<InventoryItem, string> callback) { Enqueue(ConsumeJob(instanceId, callback), failure => callback(null, failure)); }
	private IEnumerator ConsumeJob(string instanceId, Action<InventoryItem, string> callback)
	{
		yield return EnsureAccountJob();
		if (error != null) { callback(null, error); yield break; }
		if (string.IsNullOrEmpty(instanceId)) { callback(null, "Item instance required"); yield break; }
		if (saved.pending_consume != null && saved.pending_consume.instance_id != instanceId) { callback(null, "Retry the pending item consumption first"); yield break; }
		if (saved.pending_consume == null)
		{
			saved.pending_consume = new ConsumeRequest { instance_id = instanceId, idempotency_key = Secret() };
			Save();
		}
		string payload = null;
		yield return AccountRequest("POST", "/inventory/consume", saved.pending_consume, true, text => payload = text);
		response = ParseResponse(payload);
		if (error == null && (response.consumed == null || response.consumed.instance_id != instanceId || response.consumed.remaining_uses < 0)) error = "Invalid item acknowledgment";
		if (error == null && response.wallet == null) error = "Invalid wallet acknowledgment";
		if (error == null || (response?.error != null && (status == 400 || status == 404 || status == 409 || status == 501)))
		{
			saved.pending_consume = null;
			Save();
		}
		if (error == null) ApplyWallet(response.wallet);
		callback(error == null ? response.consumed : null, error);
	}

	public void OpenContainer(string instanceId, string keyInstanceId, Action<Response, string> callback) { Enqueue(OpenContainerJob(instanceId, keyInstanceId ?? "", callback), failure => callback(null, failure)); }
	private IEnumerator OpenContainerJob(string instanceId, string keyInstanceId, Action<Response, string> callback)
	{
		yield return EnsureAccountJob();
		if (error != null) { callback(null, error); yield break; }
		if (string.IsNullOrEmpty(instanceId)) { callback(null, "Container instance required"); yield break; }
		if (saved.pending_open != null && (saved.pending_open.instance_id != instanceId || saved.pending_open.key_instance_id != keyInstanceId)) { callback(null, "Retry the pending container opening first"); yield break; }
		if (saved.pending_open == null)
		{
			saved.pending_open = new OpenRequest { instance_id = instanceId, key_instance_id = keyInstanceId, idempotency_key = Secret() };
			Save();
		}
		string payload = null;
		yield return AccountRequest("POST", "/inventory/open", saved.pending_open, true, text => payload = text);
		response = ParseResponse(payload);
		if (error == null && (response.container == null || response.container.instance_id != instanceId || response.container.remaining_uses < 0 || response.inventory == null || response.granted_items == null || response.granted_items.Length == 0 || string.IsNullOrEmpty(response.source) || string.IsNullOrEmpty(response.revision) || (keyInstanceId.Length == 0 ? response.key != null : response.key == null || response.key.instance_id != keyInstanceId || response.key.remaining_uses < 0))) error = "Invalid container acknowledgment";
		if (error == null)
		{
			foreach (var item in response.granted_items)
				if (item == null || string.IsNullOrEmpty(item.item_id) || string.IsNullOrEmpty(item.instance_id) || item.remaining_uses < 1) { error = "Invalid container reward"; break; }
		}
		if (error == null || (response?.error != null && (status == 400 || status == 404 || status == 422 || status == 501 || (status == 409 && (response.error.code == "key_not_owned" || response.error.code == "inventory_limit" || response.error.code == "item_not_owned" || response.error.code == "not_a_container")))))
		{
			saved.pending_open = null;
			Save();
		}
		callback(error == null ? response : null, error);
	}

	public void UnavailableFeature(string path, bool post, Action<string> callback) { Enqueue(UnavailableJob(path, post, callback), callback); }
	private IEnumerator UnavailableJob(string path, bool post, Action<string> callback)
	{
		yield return Authenticate();
		if (error == null) yield return Request(post ? "POST" : "GET", path, post ? "{}" : null);
		callback(error ?? "This service capability is not implemented; no items were changed");
	}

	private IEnumerator ConfigJob(Action<string> callback)
	{
		yield return Request("GET", "/config", null, false);
		if (error == null && (response.values == null || response.source != "reconstructed_defaults")) error = "Invalid configuration response";
		if (error == null && !OfflineBackend.ApplyConfig(response.values)) error = "Invalid configuration values";
		if (error != null) OfflineBackend.MarkConfigUnavailable(error);
		callback?.Invoke(error);
	}

	public void PostLevelClear(int level)
	{
		if (level < 1 || level > 1000000) return;
		saved.pending_level = Math.Max(saved.pending_level, level);
		Save();
		Connect(failure => { if (failure != null) PopupUI.ShowToast("Level stat pending; will retry on connection"); });
	}

	public void PostSlotLevel(int level)
	{
		if (level < 1 || level > 1000000) return;
		saved.pending_slot_level = Math.Max(saved.pending_slot_level, level);
		Save();
		Connect(failure => { if (failure != null) PopupUI.ShowToast("Slot stat pending; will retry on connection"); });
	}

	private IEnumerator SyncSlot()
	{
		if (saved.pending_slot_level <= 0) yield break;
		int level = saved.pending_slot_level;
		yield return Request("POST", "/stats/slot", new SlotRequest { level = level });
		if (error != null) yield break;
		if (response.player == null || response.player.slot_machine_level < level) { error = "Invalid slot stat acknowledgment"; yield break; }
		CurrentPlayer = response.player;
		if (saved.pending_slot_level == level) saved.pending_slot_level = 0;
		Save();
	}

	public void PostEndlessScore(int score)
	{
		if (score < 0) return;
		if (string.IsNullOrEmpty(saved.pending_endless_key) || score > saved.pending_endless_score)
		{
			try
			{
				// A fresh key retires an unacknowledged lower score; the server keeps the best value regardless.
				string key = Secret();
				saved.pending_endless_score = score;
				saved.pending_endless_key = key;
				Save();
			}
			catch (Exception) { PopupUI.ShowToast("Score could not be queued securely"); return; }
		}
		Connect(failure => { if (failure != null) PopupUI.ShowToast("Score pending; will retry on connection"); });
	}

	public void Leaderboard(int limit, int offset, Action<Entry[], string> callback) { Enqueue(LeaderboardJob(limit, offset, callback), failure => callback(new Entry[0], failure)); }
	private IEnumerator LeaderboardJob(int limit, int offset, Action<Entry[], string> callback)
	{
		return BoardJob("", limit, offset, callback);
	}

	public void Board(string query, int limit, int offset, Action<Entry[], string> callback) { Enqueue(BoardJob(query, limit, offset, callback), failure => callback(new Entry[0], failure)); }
	private IEnumerator BoardJob(string query, int limit, int offset, Action<Entry[], string> callback)
	{
		yield return Request("GET", "/leaderboard?limit=" + Mathf.Clamp(limit, 1, 100) + "&offset=" + Mathf.Max(0, offset) + query, null, false);
		if (error == null && response.entries == null) error = "Invalid leaderboard response";
		callback(error == null ? response.entries : new Entry[0], error);
	}

	public void MyRanking(Action<Entry, string> callback) { Enqueue(MyRankingJob(callback), failure => callback(null, failure)); }
	private IEnumerator MyRankingJob(Action<Entry, string> callback)
	{
		return MyBoardJob("", callback);
	}

	public void MyBoard(string query, Action<Entry, string> callback) { Enqueue(MyBoardJob(query, callback), failure => callback(null, failure)); }
	private IEnumerator MyBoardJob(string query, Action<Entry, string> callback)
	{
		yield return Authenticate();
		if (error == null) yield return Recover();
		if (error == null) yield return Request("GET", "/leaderboard/me" + (query.Length == 0 ? "" : "?" + query.TrimStart('&')));
		callback(error == null ? response.entry : null, error);
	}
}
