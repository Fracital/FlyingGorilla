using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class RankedRecoveryChecks
{
	private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
	private const BindingFlags AllInstance = PrivateInstance | BindingFlags.Public;
	private const string OriginalName = "Original registration";
	private const string InstallNameKey = "FlyingGorilla.InstallName";
	private static readonly string RegistrationKey = new string('a', 64);
	private const string Pending = ",\"pending_level\":3,\"pending_endless_score\":42,\"pending_endless_key\":\"pending-key\"";
	private const string PlayerJson = "{\"id\":\"player-one\",\"display_name\":\"Original registration\"}";

	private sealed class Step
	{
		public string method, path, json, failure, name;
		public long status;
		public Action<object> inspect;
		public Step(string method, string path, long status, string json = "{}", string failure = null, string name = null)
		{ this.method = method; this.path = path; this.status = status; this.json = json; this.failure = failure; this.name = name; }
	}

	private sealed class Harness : IDisposable
	{
		public readonly RankedApi api;
		public readonly string storageKey = "RankedRecoveryChecks." + Guid.NewGuid().ToString("N");
		private readonly GameObject host;
		private readonly Type savedType = typeof(RankedApi).GetNestedType("SavedState", BindingFlags.NonPublic);
		public Harness(string json)
		{
			host = new GameObject("Ranked recovery check") { hideFlags = HideFlags.HideAndDontSave };
			host.SetActive(false);
			api = host.AddComponent<RankedApi>();
			Set("storageKey", storageKey);
			Load(json);
			PlayerPrefs.SetString(storageKey, json);
		}
		public void Load(string json)
		{
			object state = JsonUtility.FromJson(json, savedType);
			FieldInfo endlessKey = savedType.GetField("pending_endless_key");
			FieldInfo endlessScore = savedType.GetField("pending_endless_score");
			if (endlessKey != null && endlessScore != null && string.IsNullOrEmpty((string)endlessKey.GetValue(state))) endlessScore.SetValue(state, 0);
			object consume = Field(state, "pending_consume");
			if (consume != null && string.IsNullOrEmpty((string)Field(consume, "idempotency_key"))) savedType.GetField("pending_consume").SetValue(state, null);
			object opening = Field(state, "pending_open");
			if (opening != null && string.IsNullOrEmpty((string)Field(opening, "idempotency_key"))) savedType.GetField("pending_open").SetValue(state, null);
			Set("saved", state);
		}
		public object Get(string field) { return typeof(RankedApi).GetField(field, PrivateInstance).GetValue(api); }
		public void Set(string field, object value) { typeof(RankedApi).GetField(field, PrivateInstance).SetValue(api, value); }
		public string State { get { return JsonUtility.ToJson(Get("saved")); } }
		public string Disk { get { return PlayerPrefs.GetString(storageKey); } }
		public string Error { get { return (string)Get("error"); } }
		public string Value(string field) { return (string)savedType.GetField(field).GetValue(Get("saved")); }
		public void Drive(string method, params Step[] steps)
		{
			DriveWithArgs(method, null, steps);
		}
		public void DriveWithArgs(string method, object[] arguments, params Step[] steps)
		{
			DriveRoutine(method, (IEnumerator)typeof(RankedApi).GetMethod(method, PrivateInstance).Invoke(api, arguments), steps);
		}
		public void DriveQueued(params Step[] steps)
		{
			object queue = Get("jobs");
			Check((int)queue.GetType().GetProperty("Count").GetValue(queue) == 1, "caller did not enqueue exactly one operation");
			object job = queue.GetType().GetMethod("Dequeue").Invoke(queue, null);
			IEnumerator routine = (IEnumerator)Field(job, "routine");
			DriveRoutine("queued card", routine, steps);
		}
		private void DriveRoutine(string method, IEnumerator root, params Step[] steps)
		{
			var stack = new Stack<IEnumerator>();
			stack.Push(root);
			int requests = 0, iterations = 0;
			while (stack.Count > 0)
			{
				Check(++iterations < 100, "coroutine did not terminate");
				IEnumerator routine = stack.Peek();
				string routineName = routine.GetType().Name;
				bool rawRequest = routineName.StartsWith("<RequestWithToken>", StringComparison.Ordinal);
				if (routineName.StartsWith("<Request>", StringComparison.Ordinal) || rawRequest)
				{
					Check(requests < steps.Length, "unexpected request or auth retry loop");
					Step step = steps[requests++];
					Check((string)Field(routine, "method") == step.method && (string)Field(routine, "path") == step.path, "unexpected request route");
					if (step.name != null)
					{
						object body = Field(routine, "body");
						Check((string)Field(body, "display_name") == step.name, "request name changed");
						if (step.path.StartsWith("/players", StringComparison.Ordinal))
						{
							object persisted = JsonUtility.FromJson(Disk, savedType);
							Check((bool)Field(persisted, "registration_name_saved"), "name not persisted before request");
							Check((string)Field(persisted, "registration_name") == step.name, "persisted name differs from payload");
							Check((string)Field(persisted, "registration_key") == (string)Field(body, "registration_key"), "key not persisted before request");
							Check(!(bool)Field(routine, "authenticated"), "registration used bearer authentication");
						}
					}
					step.inspect?.Invoke(Field(routine, "body"));
					Set("status", step.status);
					Set("response", RankedApi.ParseResponse(step.json));
					Set("error", step.failure);
					if (rawRequest) ((Action<string>)Field(routine, "raw"))?.Invoke(step.json);
					stack.Pop();
					continue;
				}
				if (!routine.MoveNext()) { stack.Pop(); continue; }
				Check(routine.Current is IEnumerator, "unexpected asynchronous operation; network execution is forbidden");
				stack.Push((IEnumerator)routine.Current);
			}
			Check(requests == steps.Length, method + ": expected " + steps.Length + " requests, got " + requests + "; " + Error);
		}
		public void Dispose()
		{
			UnityEngine.Object.DestroyImmediate(host);
			PlayerPrefs.DeleteKey(storageKey);
			PlayerPrefs.Save();
		}
	}

	private static object Field(object target, string field) { return target.GetType().GetField(field, AllInstance).GetValue(target); }
	private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
	private static bool HasPendingStat(Harness test, bool endless)
	{
		return endless ? !string.IsNullOrEmpty(test.Value("pending_endless_key")) : (int)Field(test.Get("saved"), "pending_level") > 0;
	}
	private static string Saved(string token = "old-token", bool credentials = true)
	{
		return "{\"token\":\"" + token + "\",\"registration_key\":\"" + RegistrationKey + "\",\"registration_name\":\"" + OriginalName
			+ "\",\"registration_name_saved\":" + (credentials ? "true" : "false") + Pending + "}";
	}
	private static string AccountSaved()
	{
		return "{\"access_token\":\"test-access\",\"refresh_token\":\"test-refresh\",\"account_id\":\"player-one\",\"is_anonymous\":true}";
	}
	private static string SecuredAccountSaved()
	{
		return "{\"access_token\":\"test-access\",\"refresh_token\":\"test-refresh\",\"account_id\":\"player-one\",\"account_created_at\":\"2026-09-01T12:00:00Z\",\"registration_name\":\"Original registration\",\"username\":\"gorilla_one\",\"is_anonymous\":false}";
	}
	private static string DirtySecuredAccountSaved()
	{
		return "{\"access_token\":\"test-access\",\"refresh_token\":\"test-refresh\",\"account_id\":\"player-one\",\"registration_key\":\"" + RegistrationKey
			+ "\",\"registration_name\":\"Original registration\",\"username\":\"gorilla_one\",\"is_anonymous\":false,\"server_cleared_level\":12"
			+ ",\"pending_level\":13,\"pending_endless_score\":500,\"pending_endless_key\":\"endless-old\",\"pending_inventory_refresh\":true,\"pending_slot_level\":7"
			+ ",\"pending_consume\":{\"instance_id\":\"old-item\",\"idempotency_key\":\"consume-old\"},\"pending_open\":{\"instance_id\":\"old-chest\",\"idempotency_key\":\"open-old\"}"
			+ ",\"pending_gatcha\":{\"count\":1,\"idempotency_key\":\"gatcha-old\"},\"pending_skin_upgrade\":{\"item_id\":2,\"idempotency_key\":\"skin-old\"}"
			+ ",\"pending_slot_spin\":{\"grade\":2,\"idempotency_key\":\"spin-old\"}}";
	}
	private static Step Unauthorized() { return new Step("GET", "/me", 401, failure: "Unauthorized"); }
	private static Step Recovery() { return new Step("POST", "/players/recover", 200, "{\"token\":\"recovered-token\",\"player\":" + PlayerJson + "}", name: OriginalName); }
	private static Step Me() { return new Step("GET", "/me", 200, "{\"player\":" + PlayerJson + "}"); }
	private static Step AccountMe()
	{
		return new Step("GET", "/me", 200, "{\"player\":{\"id\":\"player-one\",\"display_name\":\"Original registration\",\"cleared_level\":7,\"player_rank\":2,\"endless_best\":42,\"slot_machine_level\":3},\"wallet\":{\"gold\":{\"base\":123.5,\"k_power\":2},\"diamond\":{\"base\":8,\"k_power\":0},\"banana\":{\"base\":2,\"k_power\":0}},\"skins\":{\"selected_skin_id\":0,\"selected_wing_id\":0,\"gatcha_cost\":{\"base\":1.3,\"k_power\":0},\"owned\":[{\"kind\":\"gorilla\",\"item_id\":0,\"level\":1,\"candy\":0},{\"kind\":\"wing\",\"item_id\":0,\"level\":1,\"candy\":0}]}}");
	}
	private static Step EmptyInventory() { return new Step("GET", "/inventory", 200, "{\"inventory\":[]}"); }

	private sealed class LocalState : IDisposable
	{
		private readonly GR_InfiniCoin.InfiniCoin gold = new GR_InfiniCoin.InfiniCoin(Inventory.Gold.Value);
		private readonly GR_InfiniCoin.InfiniCoin diamond = new GR_InfiniCoin.InfiniCoin(Inventory.Diamond.Value);
		private readonly GR_InfiniCoin.InfiniCoin banana = new GR_InfiniCoin.InfiniCoin(Inventory.BananaValue.Value);
		private readonly int selectedSkin = GorillaSkinManager.SelectedCharacterId;
		private readonly int selectedWing = GorillaWing.GetCurrentWingId();
		private readonly List<RankedApi.SkinItem> gorillas = new List<RankedApi.SkinItem>();
		private readonly bool[] wings = GorillaWing.IsHavingWings == null ? null : (bool[])GorillaWing.IsHavingWings.Clone();

		public LocalState()
		{
			foreach (GorillaSkinAsset asset in GorillaSkinAssets.Instance.gorillaSkinsAsset)
			{
				GorillaData data = GorillaSkinDataController.Instance.FindDataById(asset.id);
				gorillas.Add(new RankedApi.SkinItem { kind = "gorilla", item_id = asset.id, level = data.Level, candy = data.Candy });
			}
		}

		public void Dispose()
		{
			Inventory.Gold.Value = gold;
			Inventory.Diamond.Value = diamond;
			Inventory.BananaValue.Value = banana;
			GorillaSkinDataController.Instance.ApplyAuthoritative(gorillas.ToArray());
			GorillaSkinManager.ChangeSelectedCharacter(selectedSkin);
			GorillaWing.IsHavingWings = wings;
			typeof(GorillaWing).GetField("_currentWing", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, selectedWing);
			PlayerPrefs.SetInt("CurrentWing", selectedWing);
			if (wings != null)
			{
				var value = new System.Text.StringBuilder(wings.Length);
				foreach (bool owned in wings) value.Append(owned ? '1' : '0');
				PlayerPrefs.SetString("WingHavingData", value.ToString());
			}
			PlayerPrefs.Save();
		}
	}

	public static int RunContainerChecks()
	{
		int passed = 0;
		foreach (string keyInstance in new[] { "", "synthetic-key" })
		using (var test = new Harness(AccountSaved()))
		{
			string receiptKey = null;
			Action<RankedApi.Response, string> failed = (reply, failure) => Check(reply == null && failure != null, "failed opening granted rewards");
			var lost = new Step("POST", "/inventory/open", 0, failure: "Lost opening response");
			lost.inspect = body =>
			{
				receiptKey = (string)Field(body, "idempotency_key");
				Check(!string.IsNullOrEmpty(receiptKey) && test.Disk.Contains(receiptKey), "opening key not persisted before request");
				Check((string)Field(body, "key_instance_id") == keyInstance, "container key changed");
			};
			test.DriveWithArgs("OpenContainerJob", new object[] { "synthetic-chest", keyInstance, failed }, lost);
			test.Load(test.Disk);
			test.DriveWithArgs("OpenContainerJob", new object[] { "different-chest", keyInstance, failed });
			Check(test.Disk.Contains(receiptKey), "conflict discarded pending opening");
			var malformed = new Step("POST", "/inventory/open", 200, "{}");
			malformed.inspect = body => Check((string)Field(body, "idempotency_key") == receiptKey, "malformed retry changed opening key");
			test.DriveWithArgs("OpenContainerJob", new object[] { "synthetic-chest", keyInstance, failed }, malformed);
			Check(Field(test.Get("saved"), "pending_open") != null, "malformed response discarded receipt");
			var reward = new RankedApi.InventoryItem { item_id = "synthetic-reward", instance_id = "synthetic-grant", remaining_uses = 2 };
			var response = new RankedApi.Response
			{
				container = new RankedApi.InventoryItem { instance_id = "synthetic-chest", remaining_uses = 0 },
				key = keyInstance.Length == 0 ? null : new RankedApi.InventoryItem { instance_id = keyInstance, remaining_uses = 0 },
				inventory = new[] { reward }, granted_items = new[] { reward }, source = "synthetic-offline-test-only", revision = "test-1"
			};
			var retry = new Step("POST", "/inventory/open", 200, JsonUtility.ToJson(response));
			retry.inspect = body => Check((string)Field(body, "idempotency_key") == receiptKey, "opening replay changed key");
			bool called = false;
			test.DriveWithArgs("OpenContainerJob", new object[] { "synthetic-chest", keyInstance, (Action<RankedApi.Response, string>)((reply, failure) => { called = true; Check(failure == null && reply.granted_items[0].remaining_uses == 2 && reply.container.remaining_uses == 0, "server opening response lost"); }) }, retry);
			Check(called && Field(test.Get("saved"), "pending_open") == null, "opening receipt not reconciled");
			Check(test.Value("access_token") == "test-access", "opening reset account identity");
			passed++;
		}
		foreach (int status in new[] { 400, 404, 422, 501 })
			using (var test = new Harness(AccountSaved()))
		{
			bool called = false;
			test.DriveWithArgs("OpenContainerJob", new object[] { "synthetic-chest", "", (Action<RankedApi.Response, string>)((reply, failure) => { called = true; Check(reply == null && failure != null, "rejection granted rewards"); }) }, new Step("POST", "/inventory/open", status, "{\"error\":{\"code\":\"container_rules_unavailable\"}}", "No approved loot"));
			Check(called && Field(test.Get("saved"), "pending_open") == null, "definitive rejection blocked future openings");
			passed++;
		}
		Debug.Log("Offline container checks passed: " + passed + "; synthetic responses only, no network calls.");
		return passed;
	}

	public static int RunChestAcquisitionChecks()
	{
		Check(!EditorApplication.isPlaying, "run checks outside Play mode");
		var originalItems = PlayFabInventory.PlayFabItemList;
		var originalEvent = PlayFabInventory.OnInventoryUpdated;
		int passed = 0;
		try
		{
			foreach (string mode in new[] { "level", "endless" })
			{
				bool endless = mode == "endless";
				string path = endless ? "/stats/endless" : "/stats/level";
				int updates = 0;
				PlayFabInventory.PlayFabItemList = new List<PlayFab.ClientModels.ItemInstance>();
				PlayFabInventory.OnInventoryUpdated = new UnityEngine.Events.UnityEvent();
				PlayFabInventory.OnInventoryUpdated.AddListener(() => updates++);
				string state = endless
					? "{\"token\":\"test-token\",\"pending_endless_score\":42,\"pending_endless_key\":\"earned-key\"}"
					: "{\"token\":\"test-token\",\"pending_level\":3}";
				using (var test = new Harness(state))
				{
					var chest = new RankedApi.InventoryItem { item_id = "chest_0", instance_id = "owned-earned-chest", remaining_uses = 1 };
					var completion = new Step("POST", path, 200, JsonUtility.ToJson(new RankedApi.Response
					{
						player = new RankedApi.Player { id = "player-one", cleared_level = 3, endless_best = 42 }, earned_chest = chest
					}));
					test.Drive("Recover", new Step("POST", path, 0, failure: "Lost submission response"));
					Check(updates == 0 && PlayFabInventory.PlayFabItemList.Count == 0 && HasPendingStat(test, endless), "lost submission invented a chest");
					test.Load(test.Disk);
					test.Drive("Recover", completion, Me(), new Step("GET", "/inventory", 503, failure: "Inventory unavailable"));
					Check(!HasPendingStat(test, endless) && (bool)Field(test.Get("saved"), "pending_inventory_refresh"), "inventory failure lost refresh or retained the submission");
					Check(updates == 0 && PlayFabInventory.PlayFabItemList.Count == 0, "submission response was treated as current inventory");
					test.Load(test.Disk);
					test.Drive("Recover", Me(), new Step("GET", "/inventory", 200, "{}"));
					Check(test.Error == "Invalid inventory response" && (bool)Field(test.Get("saved"), "pending_inventory_refresh"), "malformed inventory lost retry");
					test.Load(test.Disk);
					test.Drive("Recover", Me(), new Step("GET", "/inventory", 200, JsonUtility.ToJson(new RankedApi.Response { inventory = new[] { chest } })));
					Check(test.Error == null && updates == 1 && !(bool)Field(test.Get("saved"), "pending_inventory_refresh"), "inventory refresh did not settle once");
					Check(PlayFabInventory.GetItemCount("chest_0") == 1 && PlayFabInventory.PlayFabItemList[0].ItemInstanceId == chest.instance_id, "earned chest is not usable by existing inventory adapter");
					test.Load(test.Disk);
					test.Drive("Recover", Me());
					Check(updates == 1 && !HasPendingStat(test, endless), "settled submission replayed on reconnect");
					passed++;
				}
			}
		}
		finally { PlayFabInventory.PlayFabItemList = originalItems; PlayFabInventory.OnInventoryUpdated = originalEvent; }
		Debug.Log("Chest acquisition transport checks passed: " + passed + "; no network calls.");
		return passed;
	}

	private static int RunAccountManagementChecks()
	{
		int passed = 0;
		string originalName = Settings.PlayerName;
		string originalDisplayName = PlayfabAuth.DisplayName;
		bool hadInstallName = PlayerPrefs.HasKey(InstallNameKey);
		string originalInstallName = PlayerPrefs.GetString(InstallNameKey, string.Empty);
		PlayerPrefs.DeleteKey(InstallNameKey);
		try
		{
			using (var test = new Harness(SecuredAccountSaved()))
			{
				bool called = false;
				var renamed = new Step("PATCH", "/account", 200,
					"{\"account\":{\"id\":\"player-one\",\"display_name\":\"New Gorilla\",\"username\":\"gorilla_one\",\"is_anonymous\":false,\"created_at\":\"2026-09-01T12:00:00Z\"}}",
					name: "New Gorilla");
				test.DriveWithArgs("RenameAccountJob", new object[] { " New Gorilla ", (Action<string>)(failure => { called = true; Check(failure == null, "account rename failed"); }) }, renamed);
				RankedApi.AccountHubSnapshot snapshot = test.api.GetAccountHubSnapshot();
				Check(called && snapshot.display_name == "New Gorilla" && snapshot.created_at == "2026-09-01T12:00:00Z"
					&& Settings.PlayerName == "New Gorilla" && PlayfabAuth.DisplayName == "New Gorilla", "account rename was not adopted consistently");
				passed++;
			}
			using (var test = new Harness(SecuredAccountSaved()))
			{
				bool called = false;
				var renamed = new Step("PATCH", "/account/username", 200,
					"{\"account\":{\"id\":\"player-one\",\"display_name\":\"Gorilla\",\"username\":\"new_gorilla\",\"is_anonymous\":false,\"created_at\":\"2026-09-01T12:00:00Z\"}}");
				test.DriveWithArgs("RenameUsernameJob", new object[] { " New_Gorilla ", (Action<string>)(failure => { called = true; Check(failure == null, "username rename failed"); }) }, renamed);
				RankedApi.AccountHubSnapshot snapshot = test.api.GetAccountHubSnapshot();
				Check(called && snapshot.username == "new_gorilla" && test.api.Username == "new_gorilla", "username rename was not adopted consistently");
				passed++;
			}
			using (var test = new Harness(SecuredAccountSaved()))
			{
				bool called = false;
				test.DriveWithArgs("ListAccountSessionsJob", new object[] { (Action<RankedApi.AccountSession[], string>)((sessions, failure) =>
				{
					called = true;
					Check(failure == null && sessions.Length == 2 && sessions[0].current && sessions[0].id == "session-current" && sessions[1].user_agent == "Firefox" && sessions[1].last_seen_at == "2026-09-02T12:00:00Z", "account sessions were not parsed");
				}) }, new Step("GET", "/account/sessions", 200,
					"{\"sessions\":[{\"id\":\"session-current\",\"last_seen_at\":\"2026-09-01T12:00:00Z\",\"user_agent\":\"Chrome\",\"current\":true},{\"id\":\"session-other\",\"last_seen_at\":\"2026-09-02T12:00:00Z\",\"user_agent\":\"Firefox\",\"current\":false}]}"));
				Check(called, "account sessions callback missing");
				passed++;
			}
			using (var test = new Harness(SecuredAccountSaved()))
			{
				bool called = false;
				test.DriveWithArgs("SignOutSessionJob", new object[] { "session-other", false, null, (Action<string>)(failure => { called = true; Check(failure == null, "session sign out failed"); }) },
					new Step("DELETE", "/account/sessions/session-other", 200, "{\"signed_out\":1}"));
				Check(called && test.api.HasSession, "remote session sign out cleared the current session");
				passed++;
			}
			using (var test = new Harness(SecuredAccountSaved()))
			{
				bool called = false;
				test.api.SignOutAll(failure => { called = true; Check(failure == null, "sign out all failed"); });
				Check(!test.api.HasSession && string.IsNullOrEmpty(test.api.AccountId) && string.IsNullOrEmpty(test.api.DeviceKey) && test.api.IsAnonymous, "sign out all was not immediate");
				test.DriveQueued(
					new Step("POST", "/auth/logout-all", 200, "{\"signed_out\":2}"));
				Check(called, "sign out all callback missing");
				passed++;
			}
			using (var test = new Harness(DirtySecuredAccountSaved()))
			{
				Inventory.PlayerRank = 9;
				Inventory.Gold.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(999));
				Inventory.Diamond.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(88));
				Inventory.BananaValue.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(77));
				Inventory.LotteryMachineLevelMax = 7;
				GamePlayManager.SetClearedLevel(12);
				PlayFabInventory.PlayFabItemList = new List<PlayFab.ClientModels.ItemInstance> { new PlayFab.ClientModels.ItemInstance { ItemId = "old-card", ItemInstanceId = "old-instance", RemainingUses = 4 } };

				bool signedOut = false;
				test.api.SignOut(failure => { signedOut = true; Check(failure == null, "sign out failed"); });
				object cleared = test.Get("saved");
				string installName = Settings.PlayerName;
				Check(IsInstallName(installName) && installName != "Gorilla" && installName != "Guest"
					&& PlayfabAuth.DisplayName == installName && test.api.GetAccountHubSnapshot().display_name == installName,
					"sign out did not restore a unique install name");
				typeof(RankedApi).GetMethod("ClearLocalAccount", PrivateInstance).Invoke(test.api, null);
				Check(Settings.PlayerName == installName && PlayerPrefs.GetString(InstallNameKey) == installName,
					"repeated sign out changed the install name");
				Check(!test.api.HasSession && test.api.ServerClearedLevel == 0 && GamePlayManager.GetClearedLevel() == 0, "sign out did not establish immediate level-zero guest progress");
				Check(Inventory.PlayerRank == -1 && Inventory.Gold.Value.baseValue == 0 && Inventory.Diamond.Value.baseValue == 0 && Inventory.BananaValue.Value.baseValue == 0 && Inventory.LotteryMachineLevelMax == 0, "sign out retained account stats or wallet");
				Check(PlayFabInventory.PlayFabItemList.Count == 0 && Field(cleared, "pending_consume") == null && Field(cleared, "pending_open") == null && Field(cleared, "pending_gatcha") == null
					&& Field(cleared, "pending_skin_upgrade") == null && Field(cleared, "pending_slot_spin") == null, "sign out retained inventory or pending account work");
				Check(GorillaSkinManager.CheckHaving(0) && GorillaSkinManager.SelectedCharacterId == 0 && GorillaWing.IsHavingWings != null && GorillaWing.IsHavingWings[0], "sign out removed the default cosmetics");
				test.DriveQueued(new Step("POST", "/auth/logout", 200, "{\"signed_out\":true}"));
				Check(signedOut, "sign out callback missing");

				bool signedIn = false;
				test.api.Login("restored", "password", failure => { signedIn = true; Check(failure == null, "restored login failed"); });
				test.DriveQueued(
					new Step("POST", "/auth/login", 200, "{\"account\":{\"id\":\"restored-player\",\"display_name\":\"Restored Gorilla\",\"username\":\"restored\",\"is_anonymous\":false},\"tokens\":{\"access_token\":\"restored-access\",\"refresh_token\":\"restored-refresh\"}}"),
					new Step("GET", "/me", 200, "{\"player\":{\"id\":\"restored-player\",\"display_name\":\"Restored Gorilla\",\"cleared_level\":7,\"player_rank\":2,\"slot_machine_level\":4},\"wallet\":{\"gold\":{\"base\":123,\"k_power\":0},\"diamond\":{\"base\":6,\"k_power\":0},\"banana\":{\"base\":3,\"k_power\":0}},\"skins\":{\"owned\":[{\"kind\":\"gorilla\",\"item_id\":0,\"level\":1,\"candy\":0},{\"kind\":\"wing\",\"item_id\":0,\"level\":1,\"candy\":0}],\"selected_skin_id\":0,\"selected_wing_id\":0},\"inventory\":[{\"item_id\":\"restored-card\",\"instance_id\":\"restored-instance\",\"remaining_uses\":2}]}"));
				Check(signedIn && test.api.ServerClearedLevel == 7 && GamePlayManager.GetClearedLevel() == 7 && Inventory.PlayerRank == 2 && Inventory.LotteryMachineLevelMax == 4, "login did not restore authoritative progression");
				Check(test.api.GetAccountHubSnapshot().display_name == "Restored Gorilla" && Settings.PlayerName == "Restored Gorilla", "login did not restore the display name");
				Check(Inventory.Gold.Value.baseValue == 123 && Inventory.Diamond.Value.baseValue == 6 && Inventory.BananaValue.Value.baseValue == 3
					&& PlayFabInventory.PlayFabItemList.Count == 1 && PlayFabInventory.PlayFabItemList[0].ItemId == "restored-card", "login did not restore authoritative wallet or inventory");
				passed++;
			}
			using (var test = new Harness(SecuredAccountSaved()))
			{
				test.DriveWithArgs("DeleteAccountJob", new object[] { (Action<string>)(failure => Check(failure == null, "account deletion failed")) },
					new Step("DELETE", "/account", 200, "{\"deleted\":true}"));
				Check(!test.api.HasSession && string.IsNullOrEmpty(test.api.AccountId) && string.IsNullOrEmpty(test.api.DeviceKey) && test.api.IsAnonymous, "account deletion kept local account state");
				passed++;
			}
		}
		finally
		{
			if (hadInstallName) PlayerPrefs.SetString(InstallNameKey, originalInstallName);
			else PlayerPrefs.DeleteKey(InstallNameKey);
			Settings.PlayerName = originalName;
			Settings.FinishSetting();
			PlayfabAuth.DisplayName = originalDisplayName;
		}
		Debug.Log("Account management transport checks passed: " + passed + "; no network calls.");
		return passed;
	}

	private static bool IsInstallName(string value)
	{
		if (string.IsNullOrEmpty(value) || value.Length != 11 || !value.StartsWith("Gorilla", StringComparison.Ordinal)) return false;
		for (int index = 7; index < value.Length; index++)
			if (value[index] < '0' || value[index] > '9') return false;
		return true;
	}

	public static void RunCompleteChecks()
	{
		EditorSceneManager.OpenScene("Assets/_Flying Gorilla/_Scenes/Title.unity", OpenSceneMode.Single);
		RunAccountHubUiChecks();
		RunAccountManagementChecks();
		Debug.Log("Complete account hub validation passed");
	}

	private static void RunAccountHubUiChecks()
	{
		PopupUI popup = UnityEngine.Object.FindFirstObjectByType<PopupUI>(FindObjectsInactive.Include);
		SettingView settings = UnityEngine.Object.FindFirstObjectByType<SettingView>(FindObjectsInactive.Include);
		Check(popup != null && popup.popUp != null, "Title scene has no popup UI");
		Check(settings != null, "Title scene has no settings view");
		Component field = settings.GetComponentInChildren<InputField>(true);
		if (field == null) field = settings.GetComponentInChildren<TMPro.TMP_InputField>(true);
		Check(field != null, "settings view has no account field template");

		PropertyInfo instanceProperty = typeof(PopupUI).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
		PopupUI originalPopup = PopupUI.Instance;
		if (originalPopup == null) instanceProperty.SetValue(null, popup);
		FieldInfo rankedInstanceField = typeof(RankedApi).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
		RankedApi originalApi = (RankedApi)rankedInstanceField.GetValue(null);
		GameObject testApiHost = null;
		if (originalApi == null)
		{
			testApiHost = new GameObject("Ranked API (account UI check)");
			RankedApi testApi = testApiHost.AddComponent<RankedApi>();
			typeof(RankedApi).GetMethod("Initialize", PrivateInstance).Invoke(testApi, null);
			rankedInstanceField.SetValue(null, testApi);
		}
		AccountModalView modal = null;
		try
		{
			typeof(SettingView).GetMethod("EnsureFrameRateField", PrivateInstance).Invoke(settings, null);
			typeof(SettingView).GetMethod("EnsureSettingsScroll", PrivateInstance).Invoke(settings, null);
			ScrollRect settingsScroll = (ScrollRect)typeof(SettingView).GetField("_settingsScrollRect", PrivateInstance).GetValue(settings);
			Check(settingsScroll != null && settingsScroll.scrollSensitivity == 35f, "settings does not use native mouse-wheel scrolling");
			GameObject scrollCapture = (GameObject)typeof(SettingView).GetField("_settingsScrollCapture", PrivateInstance).GetValue(settings);
			RectTransform scrollCaptureRect = scrollCapture != null ? scrollCapture.transform as RectTransform : null;
			Image scrollCaptureImage = scrollCapture != null ? scrollCapture.GetComponent<Image>() : null;
			Check(scrollCaptureRect != null && scrollCaptureRect.anchorMin == Vector2.zero && scrollCaptureRect.anchorMax == Vector2.one && scrollCaptureRect.offsetMin == Vector2.zero && scrollCaptureRect.offsetMax == Vector2.zero, "settings scroll capture does not cover the full view");
			Check(scrollCaptureImage != null && scrollCaptureImage.raycastTarget && scrollCapture.transform.GetSiblingIndex() == 0, "settings scroll capture blocks controls or cannot receive pointer gestures");
			typeof(SettingView).GetMethod("EnsureAccountRows", PrivateInstance).Invoke(settings, null);
			GameObject accountRow = (GameObject)typeof(SettingView).GetField("_accountRow", PrivateInstance).GetValue(settings);
			Check(accountRow != null, "settings account row was not built");
			Check(accountRow.GetComponentsInChildren<InputField>(true).Length == 0, "settings account row still contains a legacy name input");
			Check(accountRow.GetComponentsInChildren<TMPro.TMP_InputField>(true).Length == 0, "settings account row still contains a TMP name input");
			Check(field.transform.parent != null && !field.transform.parent.gameObject.activeSelf, "legacy settings name row is still visible");
			int accountRows = 0;
			Transform[] settingChildren = settings.GetComponentsInChildren<Transform>(true);
			for (int i = 0; i < settingChildren.Length; i++)
			{
				if (settingChildren[i].name == "AccountRow") accountRows++;
			}
			Check(accountRows == 1, "settings contains duplicate account rows");
			Button accountButton = accountRow.GetComponent<Button>();
			Check(accountButton != null && accountButton.onClick.GetPersistentEventCount() == 0, "settings account row is not a runtime button");

			accountButton.onClick.Invoke();
			modal = AccountModalView.Instance;
			Check(modal != null && modal.gameObject.activeSelf, "first account-button click did not open the modal");
			GameObject management = (GameObject)typeof(AccountModalView).GetField("_managementPanel", PrivateInstance).GetValue(modal);
			Check(management != null && management.transform.childCount == 6, "account management controls are incomplete");
			Check(management.transform.GetChild(0).name == "EditdisplaynameButton" && management.transform.GetChild(1).name == "EditusernameButton", "identity edit actions are not adjacent in the first row");
			Check(management.transform.Find("SignoutallButton") == null, "sign out all is still in the account hub");
			Button sessionsSignOutAll = (Button)typeof(AccountModalView).GetField("_sessionsSignOutAllButton", PrivateInstance).GetValue(modal);
			Check(sessionsSignOutAll != null && sessionsSignOutAll.transform.GetSiblingIndex() == 0, "sign out all is not above the session list");
			Check(typeof(AccountModalView).GetField("_usernameRow", PrivateInstance).GetValue(modal) != null, "account username/name row missing");
			Check(typeof(AccountModalView).GetField("_passwordRow", PrivateInstance).GetValue(modal) != null, "account password row missing");
			RectTransform container = management.transform.parent as RectTransform;
			Check(container != null && container.sizeDelta.x >= 440f, "account modal is too narrow for its controls");
			Check(container != null && container.sizeDelta.y >= 430f, "account modal is too short for its controls");
		}
		finally
		{
			if (modal != null) UnityEngine.Object.DestroyImmediate(modal.gameObject);
			rankedInstanceField.SetValue(null, originalApi);
			if (testApiHost != null) UnityEngine.Object.DestroyImmediate(testApiHost);
			if (originalPopup == null) instanceProperty.SetValue(null, null);
		}
		Debug.Log("Native account hub construction checks passed");
	}

	[MenuItem("Tools/Flying Gorilla/Check Ranked Recovery")]
	public static void RunAll()
	{
		using var localState = new LocalState();
		int originalRank = Inventory.PlayerRank;
		var originalItems = PlayFabInventory.PlayFabItemList;
		var originalInventoryEvent = PlayFabInventory.OnInventoryUpdated;
		PlayFabInventory.OnInventoryUpdated = new UnityEngine.Events.UnityEvent();
		var remoteValues = typeof(OfflineBackend).GetField("RemoteValues", BindingFlags.Static | BindingFlags.NonPublic);
		var offline = typeof(OfflineBackend).GetField("<RemoteConfigOffline>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
		var warned = (HashSet<string>)typeof(OfflineBackend).GetField("Warned", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		object originalValues = remoteValues.GetValue(null), originalOffline = offline.GetValue(null);
		var originalWarnings = new HashSet<string>(warned);
		warned.Add("RemoteConfig");
		warned.Add("PlayFab:CardOperation");
		try { RunProgressionFlowChecks(); RunContainerChecks(); RunAccountManagementChecks(); }
		finally { PlayFabInventory.PlayFabItemList = originalItems; PlayFabInventory.OnInventoryUpdated = originalInventoryEvent; Inventory.PlayerRank = originalRank; remoteValues.SetValue(null, originalValues); offline.SetValue(null, originalOffline); warned.Clear(); warned.UnionWith(originalWarnings); }
	}

	private static void RunProgressionFlowChecks()
	{
		int originalStage = GamePlayManager.StageLevel;
		int originalCleared = GamePlayManager.GetClearedLevel();
		try
		{
			GamePlayManager.SetClearedLevel(0);
			GamePlayManager.SetStageLevel(0);
			UIManager.SelectNextRankedStage();
			Check(GamePlayManager.StageLevel == 1, "level-mode entry from stage 0 reloaded stage 0");

			GamePlayManager.SetClearedLevel(1);
			GamePlayManager.SetStageLevel(-1);
			const string payoutID = "banana-payout";
			const string presence = "{\"v\":1,\"event\":\"run.presence\",\"body\":{\"active\":false,\"owner\":true}}";
			const string payout = "{\"v\":1,\"id\":\"banana-payout\",\"ok\":true,\"body\":{\"awarded\":12}}";
			Check(!RankedApi.IsSocketResponseFor(presence, payoutID), "run.presence was accepted as the Banana Rush payout response");
			Check(RankedApi.IsSocketResponseFor(payout, payoutID), "matching Banana Rush payout response was ignored");
			UIManager.SelectNextRankedStage();
			Check(GamePlayManager.StageLevel == 2, "Banana Rush completion did not return to the next ranked level");

			GamePlayManager.SetClearedLevel(2);
			UIManager.SelectNextRankedStage();
			Check(GamePlayManager.StageLevel == 3, "second ranked clear did not advance linearly");
		}
		finally
		{
			GamePlayManager.SetClearedLevel(originalCleared);
			GamePlayManager.SetStageLevel(originalStage);
		}
		Debug.Log("Ranked progression flow checks passed: stage 0, Banana Rush presence/payout, and linear advance");
	}

	private static void RunChecks()
	{
		Check(!EditorApplication.isPlaying, "run checks outside Play mode");
		int passed = 0;
		string desiredName = (Settings.PlayerName ?? "").Trim();
		using (var test = new Harness(AccountSaved()))
		{
			test.Drive("RefreshProgress", AccountMe());
			Check(test.api.ServerClearedLevel == 7 && Math.Abs(Inventory.Gold.Value.baseValue - 123.5) < 0.001 && Inventory.Gold.Value.kPower == 2, "authoritative wallet or progress was not applied");
			passed++;
		}
		using (var test = new Harness(AccountSaved()))
		{
			string key = null;
			var lost = new Step("POST", "/gatcha/draw", 0, failure: "Lost draw response");
			lost.inspect = body =>
			{
				key = (string)Field(body, "idempotency_key");
				Check((int)Field(body, "count") == 2 && !string.IsNullOrEmpty(key) && test.Disk.Contains(key), "draw was not persisted before request");
			};
			test.DriveWithArgs("DrawGatchaJob", new object[] { 2, (Action<RankedApi.GatchaResponse, string>)((reply, failure) => Check(reply == null && failure != null, "lost draw granted rewards")) }, lost);
			test.Load(test.Disk);
			var drawReply = new RankedApi.GatchaResponse
			{
				results = new[] { new RankedApi.GatchaResult { is_new = true, item_type = 0, item_id = 3 }, new RankedApi.GatchaResult { is_new = true, item_type = 1, item_id = 2 } },
				wallet = new RankedApi.Wallet { gold = new RankedApi.WalletValue { @base = 0 }, diamond = new RankedApi.WalletValue { @base = 5.4 }, banana = new RankedApi.WalletValue { @base = 1 } },
				skins = new RankedApi.SkinState { owned = new[] { new RankedApi.SkinItem { kind = "gorilla", item_id = 0, level = 1 }, new RankedApi.SkinItem { kind = "gorilla", item_id = 3, level = 1 }, new RankedApi.SkinItem { kind = "wing", item_id = 0, level = 1 }, new RankedApi.SkinItem { kind = "wing", item_id = 2, level = 1 } } }
			};
			var retry = new Step("POST", "/gatcha/draw", 200, JsonUtility.ToJson(drawReply));
			retry.inspect = body => Check((int)Field(body, "count") == 2 && (string)Field(body, "idempotency_key") == key, "draw retry changed count or key");
			bool called = false;
			test.DriveWithArgs("DrawGatchaJob", new object[] { 1, (Action<RankedApi.GatchaResponse, string>)((reply, failure) => { called = true; Check(failure == null && reply.results.Length == 2, "draw retry lost results"); }) }, retry);
			Check(called && Field(test.Get("saved"), "pending_gatcha") == null && Math.Abs(Inventory.Diamond.Value.baseValue - 5.4) < 0.001, "draw retry did not reconcile state");
			passed++;
		}
		using (var test = new Harness(AccountSaved()))
		{
			string key = null;
			var lost = new Step("POST", "/slot/spin", 0, failure: "Lost spin response");
			lost.inspect = body =>
			{
				key = (string)Field(body, "idempotency_key");
				Check((int)Field(body, "grade") == 2 && !string.IsNullOrEmpty(key) && test.Disk.Contains(key), "slot spin was not persisted before request");
			};
			test.DriveWithArgs("SpinSlotJob", new object[] { 2, (Action<RankedApi.SlotSpinResponse, string>)((reply, failure) => Check(reply == null && failure != null, "lost slot response advanced animation")) }, lost);
			test.Load(test.Disk);
			var spinReply = new RankedApi.SlotSpinResponse
			{
				reels = new[] { 2, 2, 2 }, win_count = 3, payout_type = "gold",
				payout = new RankedApi.WalletValue { @base = 50 },
				wallet = new RankedApi.Wallet { gold = new RankedApi.WalletValue { @base = 146 }, diamond = new RankedApi.WalletValue { @base = 5 }, banana = new RankedApi.WalletValue { @base = 1 } }
			};
			var retry = new Step("POST", "/slot/spin", 200, JsonUtility.ToJson(spinReply));
			retry.inspect = body => Check((int)Field(body, "grade") == 2 && (string)Field(body, "idempotency_key") == key, "slot replay changed grade or key");
			bool called = false;
			test.DriveWithArgs("SpinSlotJob", new object[] { 0, (Action<RankedApi.SlotSpinResponse, string>)((reply, failure) => { called = true; Check(failure == null && reply.reels[0] == 2 && reply.win_count == 3, "slot replay lost server outcome"); }) }, retry);
			Check(called && Field(test.Get("saved"), "pending_slot_spin") == null && Math.Abs(Inventory.Gold.Value.baseValue - 146) < 0.001, "slot replay did not reconcile wallet");
			passed++;
		}
		using (var test = new Harness(AccountSaved()))
		{
			string key = null;
			var lost = new Step("POST", "/skins/upgrade", 0, failure: "Lost upgrade response");
			lost.inspect = body =>
			{
				key = (string)Field(body, "idempotency_key");
				Check((int)Field(body, "item_id") == 0 && !string.IsNullOrEmpty(key) && test.Disk.Contains(key), "upgrade was not persisted before request");
			};
			test.DriveWithArgs("UpgradeSkinJob", new object[] { 0, (Action<RankedApi.SkinUpgradeResponse, string>)((reply, failure) => Check(reply == null && failure != null, "lost upgrade changed skin")) }, lost);
			test.Load(test.Disk);
			var upgradeReply = new RankedApi.SkinUpgradeResponse
			{
				success = true, old_level = 2, new_level = 3,
				skins = new RankedApi.SkinState { owned = new[] { new RankedApi.SkinItem { kind = "gorilla", item_id = 0, level = 3, candy = 1 }, new RankedApi.SkinItem { kind = "wing", item_id = 0, level = 1 } } }
			};
			var retry = new Step("POST", "/skins/upgrade", 200, JsonUtility.ToJson(upgradeReply));
			retry.inspect = body => Check((int)Field(body, "item_id") == 0 && (string)Field(body, "idempotency_key") == key, "upgrade retry changed item or key");
			bool called = false;
			test.DriveWithArgs("UpgradeSkinJob", new object[] { 3, (Action<RankedApi.SkinUpgradeResponse, string>)((reply, failure) => { called = true; Check(failure == null && reply.old_level == 2 && reply.new_level == 3, "upgrade retry lost result"); }) }, retry);
			Check(called && Field(test.Get("saved"), "pending_skin_upgrade") == null && GorillaSkinManager.FindDataById(0).Level == 3 && GorillaSkinManager.FindDataById(0).Candy == 1, "upgrade retry did not reconcile state");
			passed++;
		}
		using (var test = new Harness("{}"))
		{
			test.Drive("Authenticate", new Step("POST", "/players", 0, failure: "Lost response", name: desiredName));
			Check(test.Value("registration_key").Length == 64 && string.IsNullOrEmpty(test.Value("token")), "lost response changed credentials");
			string persisted = test.Disk;
			test.Load(persisted);
			test.Drive("Authenticate", new Step("POST", "/players", 0, failure: "Lost again", name: desiredName));
			Check(test.Disk == persisted, "retry changed persisted registration");
			passed++;
		}
		using (var test = new Harness(Saved("")))
		{
			test.Drive("Authenticate", new Step("POST", "/players", 200, "{\"token\":\"ack-token\",\"player\":" + PlayerJson + "}", name: OriginalName), Me());
			Check(test.Value("token") == "ack-token", "registration acknowledgment not saved");
			if (desiredName != OriginalName)
				test.Drive("SyncName", new Step("PATCH", "/me", 200, JsonUtility.ToJson(new RankedApi.Response { player = new RankedApi.Player { id = "player-one", display_name = desiredName } }), name: desiredName));
			Check(test.Value("registration_name") == OriginalName, "rename replaced registration snapshot");
			passed++;
		}
		using (var test = new Harness(Saved()))
		{
			test.Drive("Authenticate", Unauthorized(), Recovery(), Me());
			Check(test.Error == null && test.Value("token") == "recovered-token", "auth recovery failed");
			Check(test.State.Contains("pending-key") && test.State.Contains("42") && (int)Field(test.Get("saved"), "pending_level") == 3, "recovery discarded pending data");
			Check(test.State == test.Disk, "recovered credentials not saved");
			passed++;
		}
		using (var test = new Harness(Saved()))
		{
			string original = test.State;
			test.Drive("Authenticate", Unauthorized(), Recovery(), Unauthorized());
			Check(test.Error.Contains("unranked") && test.State == original && test.Disk == original, "second 401 lost state or lacked actionable failure");
			passed++;
		}
		foreach (long status in new long[] { 401, 409, 503, 0, 200 })
		{
			using (var test = new Harness(Saved()))
			{
				string original = test.State;
				test.Drive("Authenticate", Unauthorized(), new Step("POST", "/players/recover", status, failure: status == 200 ? null : "Recovery failed", name: OriginalName));
				Check(test.Error.Contains("unranked") && test.State == original && test.Disk == original, "failed recovery lost credentials or pending data");
				passed++;
			}
		}
		foreach (string state in new[] { Saved(credentials: false), "{\"token\":\"legacy-token\"" + Pending + "}" })
		{
			using (var test = new Harness(state))
			{
				string original = test.State, disk = test.Disk;
				test.Drive("Authenticate", Unauthorized());
				Check(test.Error.Contains("unranked") && test.State == original && test.Disk == disk, "legacy 401 created or discarded account data");
				passed++;
			}
		}
		using (var test = new Harness(Saved("", false)))
		{
			string original = test.State, disk = test.Disk;
			test.Drive("Authenticate");
			Check(test.Error.Contains("legacy") && test.State == original && test.Disk == disk, "legacy original name was guessed");
			passed++;
		}
		using (var test = new Harness(Saved()))
		{
			test.Drive("Authenticate", new Step("GET", "/me", 503, failure: "Offline"));
			Check(test.Error == "Offline", "non-401 triggered auth recovery");
			passed++;
		}
		using (var test = new Harness("{}"))
		{
			test.Drive("Authenticate", new Step("POST", "/players", 200, "{\"token\":\"ack-token\",\"player\":" + PlayerJson + "}", name: desiredName), Unauthorized());
			Check(test.Error.Contains("unranked") && test.Value("token") == "ack-token", "new registration entered recovery loop or discarded token");
			passed++;
		}
		string endlessState = "{\"token\":\"test-token\",\"pending_endless_score\":42,\"pending_endless_key\":\"endless-key\"}";
		foreach (bool submissionLost in new[] { true, false })
		{
			using (var test = new Harness(endlessState))
			{
				test.Load(test.Disk);
				var submission = new Step("POST", "/stats/endless", submissionLost ? 503 : 200,
					"{\"player\":{\"id\":\"player-one\",\"endless_best\":42}}", submissionLost ? "Score service unavailable" : null);
				submission.inspect = body => Check((int)Field(body, "score") == 42 && (string)Field(body, "idempotency_key") == "endless-key", "endless submission payload changed");
				var steps = new List<Step> { submission };
				if (!submissionLost) steps.Add(Me());
				test.Drive("Recover", steps.ToArray());
				Check(submissionLost
					? test.Value("pending_endless_key") == "endless-key" && (int)Field(test.Get("saved"), "pending_endless_score") == 42
					: string.IsNullOrEmpty(test.Value("pending_endless_key")), "pending score not resolved correctly");
				passed++;
			}
		}
		using (var test = new Harness(endlessState))
		{
			var lost = new Step("POST", "/stats/endless", 0, failure: "Lost score response");
			lost.inspect = body => Check((int)Field(body, "score") == 42, "endless score payload changed");
			test.Drive("Recover", lost);
			Check(test.Value("pending_endless_key") == "endless-key" && test.State.Contains("42"), "lost score response discarded pending score");
			test.Load(test.Disk);
			var retry = new Step("POST", "/stats/endless", 200, "{\"player\":{\"id\":\"player-one\",\"endless_best\":42}}");
			retry.inspect = body => Check((string)Field(body, "idempotency_key") == "endless-key", "score replay changed the idempotency key");
			test.Drive("Recover", retry, Me());
			Check(string.IsNullOrEmpty(test.Value("pending_endless_key")), "endless acknowledgment not reconciled");
			passed++;
		}
		using (var test = new Harness("{\"token\":\"test-token\",\"pending_slot_level\":7}"))
		{
			var lost = new Step("POST", "/stats/slot", 503, failure: "Unavailable");
			lost.inspect = body => Check((int)Field(body, "level") == 7, "slot payload changed");
			test.Drive("SyncSlot", lost);
			Check((int)Field(test.Get("saved"), "pending_slot_level") == 7, "slot retry discarded");
			test.Drive("SyncSlot", new Step("POST", "/stats/slot", 200, "{\"player\":{\"id\":\"player-one\",\"slot_machine_level\":7}}"));
			Check((int)Field(test.Get("saved"), "pending_slot_level") == 0, "slot acknowledgment not saved");
			passed++;
		}
		foreach (string board in new[] { "EndlessModeScore", "EndlessModeScore2", "LevelMode", "SlotMachineLevel" })
		{
			using (var test = new Harness("{\"token\":\"test-token\"}"))
			{
				string query = PlayFabLeaderboard.BoardQuery(board);
				bool called = false;
				Action<RankedApi.Entry[], string> callback = (entries, failure) => { called = true; Check(failure == null && entries.Length == 1 && entries[0].score == 42, "board score lost"); };
				test.DriveWithArgs("BoardJob", new object[] { query, 100, 0, callback }, new Step("GET", "/leaderboard?limit=100&offset=0" + query, 200, "{\"entries\":[{\"player_id\":\"player-one\",\"score\":42}]}"));
				Check(called, "board callback missing");
				Action<RankedApi.Entry, string> self = (entry, failure) => Check(failure == null && entry != null && entry.score == 42, "self score lost");
				test.DriveWithArgs("MyBoardJob", new object[] { query, self }, Me(), Me(), new Step("GET", "/leaderboard/me" + (query.Length == 0 ? "" : "?" + query.TrimStart('&')), 200, "{\"entry\":{\"player_id\":\"player-one\",\"score\":42}}"));
				passed++;
			}
		}
		using (var test = new Harness("{\"token\":\"test-token\",\"pending_level\":3}"))
		{
			var lost = new Step("POST", "/stats/level", 503, failure: "Level service unavailable");
			lost.inspect = body => Check((int)Field(body, "level") == 3, "level payload changed");
			test.Drive("Recover", lost);
			Check((int)Field(test.Get("saved"), "pending_level") == 3, "level retry discarded");
			test.Drive("Recover", new Step("POST", "/stats/level", 200, "{\"player\":{\"id\":\"player-one\",\"cleared_level\":2}}"));
			Check(test.Error == "Invalid level stat acknowledgment" && (int)Field(test.Get("saved"), "pending_level") == 3, "regressive acknowledgment cleared the pending level");
			test.Drive("Recover", new Step("POST", "/stats/level", 200, "{\"player\":{\"id\":\"player-one\",\"cleared_level\":5}}"), Me());
			Check((int)Field(test.Get("saved"), "pending_level") == 0, "level acknowledgment not saved");
			passed++;
		}
		using (var test = new Harness("{}"))
		{
			bool called = false;
			test.DriveWithArgs("ConfigJob", new object[] { (Action<string>)(failure => { called = true; Check(failure != null, "invalid config reported success"); }) }, new Step("GET", "/config", 200, "{\"source\":\"reconstructed_defaults\",\"values\":[]}"));
			Check(called, "config callback missing");
			passed++;
		}
		using (var test = new Harness(AccountSaved()))
		{
			bool called = false;
			test.DriveWithArgs("InventoryJob", new object[] { (Action<RankedApi.InventoryItem[], string>)((items, failure) => { called = true; Check(failure == null && items.Length == 1 && items[0].remaining_uses == 2, "inventory mapping failed"); }) },
				new Step("GET", "/inventory", 200, "{\"inventory\":[{\"item_id\":\"gold_x2\",\"instance_id\":\"owned\",\"remaining_uses\":2}]}"));
			Check(called, "inventory callback missing");
			string key = null;
			var lost = new Step("POST", "/inventory/consume", 0, failure: "Lost consumption response");
			lost.inspect = body => { key = (string)Field(body, "idempotency_key"); Check(!string.IsNullOrEmpty(key) && test.Disk.Contains(key), "consumption key not persisted first"); };
			test.DriveWithArgs("ConsumeJob", new object[] { "owned", (Action<RankedApi.InventoryItem, string>)((item, failure) => Check(item == null && failure != null, "lost response credited an item")) }, lost);
			test.Load(test.Disk);
			var retry = new Step("POST", "/inventory/consume", 200, "{\"consumed\":{\"item_id\":\"gold_x2\",\"instance_id\":\"owned\",\"remaining_uses\":1},\"wallet\":{\"gold\":{\"base\":20,\"k_power\":0},\"diamond\":{\"base\":5,\"k_power\":0},\"banana\":{\"base\":1,\"k_power\":0}}}");
			retry.inspect = body => Check((string)Field(body, "idempotency_key") == key, "consumption replay changed key");
			test.DriveWithArgs("ConsumeJob", new object[] { "owned", (Action<RankedApi.InventoryItem, string>)((item, failure) => Check(failure == null && item.remaining_uses == 1 && Math.Abs(Inventory.Gold.Value.baseValue - 20) < 0.001, "consumption acknowledgment lost")) }, retry);
			Check(Field(test.Get("saved"), "pending_consume") == null, "consumption receipt not reconciled");
			passed++;
		}
		using (var test = new Harness("{}"))
		{
			var defaults = (Dictionary<string, object>)typeof(OfflineBackend).GetField("Defaults", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
			var values = new List<RankedApi.ConfigValue>();
			foreach (var value in defaults) values.Add(new RankedApi.ConfigValue { key = value.Key, value = Convert.ToString(value.Value, System.Globalization.CultureInfo.InvariantCulture) });
			string json = JsonUtility.ToJson(new RankedApi.Response { source = "reconstructed_defaults", values = values.ToArray() });
			test.DriveWithArgs("ConfigJob", new object[] { (Action<string>)(failure => Check(failure == null && !OfflineBackend.RemoteConfigOffline && OfflineBackend.GetDouble("EndlessModeStartSpeed") == 25, "valid config not activated")) }, new Step("GET", "/config", 200, json));
			passed++;
		}
		using (var test = new Harness("{}"))
		{
			bool called = false;
			Action<RankedApi.Entry[], string> callback = (entries, failure) =>
			{
				called = true;
				Check(failure == "Invalid leaderboard response" && entries.Length == 0, "malformed board reported success");
			};
			test.DriveWithArgs("BoardJob", new object[] { "&mode=endless", 10, 0, callback },
				new Step("GET", "/leaderboard?limit=10&offset=0&mode=endless", 200, "{}"));
			Check(called, "malformed board callback missing");
			passed++;
		}
		using (var test = new Harness(endlessState))
		{
			test.Drive("Recover", new Step("POST", "/stats/endless", 200, "{\"player\":{\"id\":\"player-one\",\"endless_best\":41}}"));
			Check(test.Error == "Invalid endless stat acknowledgment" && test.Value("pending_endless_key") == "endless-key", "bad acknowledgment cleared the pending score");
			test.Drive("Recover", new Step("POST", "/stats/endless", 409, "{\"error\":{\"code\":\"idempotency_conflict\"}}", "Score already recorded"), Me());
			Check(string.IsNullOrEmpty(test.Value("pending_endless_key")), "definitive rejection kept retrying the same key");
			passed++;
		}
		foreach (string cardId in new[] { "gold_x2", "diamond_x2" })
		{
			using (var test = new Harness(AccountSaved()))
			{
				var singleton = typeof(RankedApi).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
				object originalApi = singleton.GetValue(null);
				var originalItems = PlayFabInventory.PlayFabItemList;
				var originalCatalog = PlayFabInventory.Catalog;
				try
				{
					singleton.SetValue(null, test.api);
					test.Set("draining", true);
					PlayFabInventory.PlayFabItemList = new List<PlayFab.ClientModels.ItemInstance> {
						new PlayFab.ClientModels.ItemInstance { ItemId = cardId, ItemInstanceId = "owned-card", RemainingUses = 1 } };
					PlayFabInventory.Catalog = new List<PlayFab.ClientModels.CatalogItem>();
					Inventory.ConsumeCard(new CardData { cardId = cardId });
					test.DriveQueued(new Step("POST", "/inventory/consume", 503, failure: "Injected card transport failure"));
					Check(PlayFabInventory.PlayFabItemList[0].RemainingUses == 1 && Field(test.Get("saved"), "pending_consume") != null, "failed card consumption changed ownership or lost retry");
					passed++;
				}
				finally
				{
					singleton.SetValue(null, originalApi);
					PlayFabInventory.PlayFabItemList = originalItems;
					PlayFabInventory.Catalog = originalCatalog;
				}
			}
		}
		Check(new PlayFabUnityIap().ProcessPurchase(null) == UnityEngine.Purchasing.PurchaseProcessingResult.Pending, "unverified purchase was acknowledged");
		passed++;
		passed += RunContainerChecks();
		Debug.Log("Ranked recovery, mode and purchase checks passed: " + passed + ". Requests intercepted before execution; no network calls or real account preference changes.");
	}
}
