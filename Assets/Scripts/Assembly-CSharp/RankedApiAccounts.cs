using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Account system and GorillaEye run transport. Split from RankedApi.cs so the
// legacy registration-key path stays intact while the account surface lands.
public sealed partial class RankedApi
{
	[Serializable]
	public sealed class PendingSegment
	{
		public string run_id;
		public int index;
		public string inputs;
		public string client_state;
		public bool final;
		public string banana_picks;
	}

	[Serializable] private sealed class AnonymousRequest { public string device_key; }
	[Serializable] private sealed class LoginRequest { public string username; public string password; }
	[Serializable] private sealed class ClaimRequest { public string username; public string password; }
	[Serializable] private sealed class PasswordRequest { public string current_password; public string new_password; }
	[Serializable] private sealed class DisplayNameRequest { public string display_name; }
	[Serializable] private sealed class UsernameRequest { public string username; }
	[Serializable] private sealed class RefreshRequest { public string refresh_token; }
	[Serializable] private sealed class RunStartRequest { public string mode; public int level; }
	[Serializable] private sealed class SkinSelectRequest { public string kind; public int item_id; }
	[Serializable] private sealed class SkinClaimRequest { public string kind; public int item_id; public string source; public int value; }
	[Serializable] private sealed class PasskeyChallenge { public string ceremony_id; }
	[Serializable] private sealed class PasskeyNameRequest { public string name; }

	[Serializable] public sealed class TokenPair
	{
		public string access_token;
		public string refresh_token;
		public int expires_in;
		public string session_id;
	}

	[Serializable] public sealed class Account
	{
		public string id;
		public string display_name;
		public string username;
		public bool is_anonymous;
		public string created_at;
	}

	[Serializable] public sealed class AccountResponse
	{
		public Account account;
		public TokenPair tokens;
		public ApiError error;
	}

	[Serializable] public sealed class AccountSession
	{
		public string id;
		public string issued_at;
		public string last_seen_at;
		public string expires_at;
		public string user_agent;
		public bool current;
	}

	[Serializable] private sealed class SessionsResponse
	{
		public AccountSession[] sessions;
		public ApiError error;
	}

	[Serializable] public sealed class AccountPasskey
	{
		public string id;
		public string name;
		public string created_at;
		public string last_used_at;
	}

	[Serializable] private sealed class PasskeysResponse
	{
		public AccountPasskey[] passkeys;
		public ApiError error;
	}

	[Serializable] public sealed class AccountHubSnapshot
	{
		public string account_id;
		public string created_at;
		public string display_name;
		public string username;
		public bool is_anonymous;
		public bool is_secured;
		public int cleared_level;
		public int player_rank;
		public int endless_best;
		public int slot_machine_level;
		public int chest_progress;
		public string gold;
		public string diamond;
		public string banana;
		public int selected_skin_id;
		public int selected_wing_id;
	}

	[Serializable] public sealed class RunChallenge
	{
		public string run_id;
		// Decimal string: a uint64 seed must not round-trip through a double.
		public string seed;
		public int tick_rate;
		public int segment_ticks;
		public int max_ticks;
		public int max_segments;
		public ApiError error;

		public ulong SeedValue =>
			ulong.TryParse(seed, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ulong value) ? value : 0UL;
	}

	[Serializable] public sealed class SegmentVerdict
	{
		[Serializable] public sealed class ServerState
		{
			public bool cleared;
		}

		public bool accepted;
		public string reason;
		public int next_index;
		public bool settled;
		public ServerState server_state;
		public Player player;
		public Wallet wallet;
		public ApiError error;
	}

	// Segment traces are large enough that an unbounded queue would grow without
	// limit while offline.
	private const int MaxQueuedSegments = 256;

	public string AccountId => saved?.account_id;
	public string AccountCreatedAt => saved?.account_created_at;
	public string Username => saved?.username;
	public bool IsAnonymous => saved == null || saved.is_anonymous;
	public bool IsSecured => saved != null && !saved.is_anonymous && !string.IsNullOrEmpty(saved.username);
	public bool HasSession => saved != null && !string.IsNullOrEmpty(saved.access_token);
	public bool RunActive { get; private set; }
	// True from the moment a clear/death final segment is queued until the server
	// commits it, so navigation cannot start a new run mid-settlement.
	public bool SettlementPending { get; private set; }
	// -1 until the server has told us; callers must show a pending state, not zero.
	public int ServerClearedLevel => saved?.server_cleared_level ?? -1;
	public string DeviceKey => saved?.registration_key;

	public AccountHubSnapshot GetAccountHubSnapshot()
	{
		Player player = CurrentPlayer;
		return new AccountHubSnapshot
		{
			account_id = AccountId ?? string.Empty,
			created_at = AccountCreatedAt ?? string.Empty,
			display_name = player?.display_name ?? saved?.registration_name ?? InstallName(),
			username = Username ?? string.Empty,
			is_anonymous = IsAnonymous,
			is_secured = IsSecured,
			cleared_level = player?.cleared_level ?? ServerClearedLevel,
			player_rank = player?.player_rank ?? 0,
			endless_best = player?.endless_best ?? 0,
			slot_machine_level = player?.slot_machine_level ?? 0,
			chest_progress = player?.chest_progress ?? 0,
			gold = Inventory.Gold?.Value?.ToString() ?? "0",
			diamond = Inventory.Diamond?.Value?.ToString() ?? "0",
			banana = Inventory.BananaValue?.Value?.ToString() ?? "0",
			selected_skin_id = GorillaSkinManager.SelectedCharacterId,
			selected_wing_id = GorillaWing.GetCurrentWingId()
		};
	}

	public static event Action AccountChanged;

	private static void NotifyAccountChanged()
	{
		try { AccountChanged?.Invoke(); }
		catch (Exception) { Debug.LogWarning("Account listener failed"); }
	}

	// Like Request, but takes an explicit bearer token and hands back the raw body
	// so account and run replies can be parsed into their own shapes.
	private IEnumerator RequestWithToken(string method, string path, object body, string bearer, Action<string> raw)
	{
		yield return SocketRequest(method, path, body, bearer, raw);
	}

	private string DeviceKeyOrNew()
	{
		if (string.IsNullOrEmpty(saved.registration_key))
		{
			saved.registration_key = Secret();
			Save();
		}
		return saved.registration_key;
	}

	private static AccountResponse ParseAccount(string json)
	{
		AccountResponse parsed = JsonUtility.FromJson<AccountResponse>(json);
		if (parsed == null) return null;
		if (parsed.account != null && string.IsNullOrEmpty(parsed.account.id)) parsed.account = null;
		if (parsed.tokens != null && string.IsNullOrEmpty(parsed.tokens.access_token)) parsed.tokens = null;
		if (parsed.error != null && string.IsNullOrEmpty(parsed.error.code) && string.IsNullOrEmpty(parsed.error.message)) parsed.error = null;
		return parsed;
	}

	// AccountRequest is the account-system transport: bearer access token, one
	// refresh-and-retry on 401, then a device-key fallback.
	private IEnumerator AccountRequest(string method, string path, object body, bool authenticated, Action<string> raw)
	{
		int generation = accountGeneration;
		yield return RawRequest(method, path, body, authenticated, raw);
		if (generation != accountGeneration) { error = "Account changed"; yield break; }
		if (error == null || status != 401 || !authenticated) yield break;

		yield return RefreshSession();
		if (generation != accountGeneration) { error = "Account changed"; yield break; }
		if (error != null)
		{
			// A dead refresh token still leaves the device key, which is enough to
			// get an anonymous account back without losing local state.
			if (!IsSecured)
			{
				error = null;
				yield return EnsureAccountJob();
			}
			if (error != null) yield break;
		}
		yield return RawRequest(method, path, body, authenticated, raw);
		if (generation != accountGeneration) error = "Account changed";
	}

	private IEnumerator RawRequest(string method, string path, object body, bool authenticated, Action<string> raw)
	{
		string payload = null;
		yield return RequestWithToken(method, path, body, authenticated ? saved.access_token : null, text => payload = text);
		raw?.Invoke(payload);
	}

	private void AdoptSession(AccountResponse reply)
	{
		if (reply?.tokens != null)
		{
			saved.access_token = reply.tokens.access_token;
			saved.refresh_token = reply.tokens.refresh_token;
		}
		if (reply?.account != null)
		{
			saved.account_id = reply.account.id;
			saved.account_created_at = reply.account.created_at;
			saved.username = reply.account.username;
			saved.is_anonymous = reply.account.is_anonymous;
			if (!string.IsNullOrEmpty(reply.account.display_name))
			{
				saved.registration_name = reply.account.display_name;
				saved.registration_name_saved = true;
				Settings.PlayerName = reply.account.display_name;
				PlayfabAuth.DisplayName = reply.account.display_name;
			}
		}
		Save();
		NotifyAccountChanged();
	}

	private IEnumerator RefreshSession()
	{
		int generation = accountGeneration;
		if (string.IsNullOrEmpty(saved.refresh_token))
		{
			error = "No session to refresh";
			yield break;
		}
		string payload = null;
		yield return RequestWithToken("POST", "/auth/refresh",
			new RefreshRequest { refresh_token = saved.refresh_token }, null, text => payload = text);
		if (generation != accountGeneration) { error = "Account changed"; yield break; }
		if (error != null)
		{
			// A reused or revoked refresh token is dead; keep the device key only.
			if (status == 401)
			{
				saved.access_token = null;
				saved.refresh_token = null;
				Save();
			}
			yield break;
		}
		AccountResponse reply = ParseAccount(payload);
		if (reply?.tokens == null) { error = "Invalid refresh response"; yield break; }
		AdoptSession(reply);
	}

	// EnsureAccountJob is the silent first-launch path: the device key becomes an
	// anonymous GorillaNNNN account with no user interaction.
	private IEnumerator EnsureAccountJob()
	{
		// Every queued operation owns its own failure state. A prior chest, slot, or
		// skin error must never short-circuit the next unrelated operation merely
		// because the authenticated session can be reused.
		error = null;
		response = null;
		status = 0;
		if (HasSession) yield break;
		int generation = accountGeneration;
		string payload = null;
		yield return RequestWithToken("POST", "/accounts/anonymous",
			new AnonymousRequest { device_key = DeviceKeyOrNew() }, null, text => payload = text);
		if (generation != accountGeneration) { error = "Account changed"; yield break; }
		if (error != null) yield break;
		AccountResponse reply = ParseAccount(payload);
		if (reply?.tokens == null || reply.account == null) { error = "Invalid account response"; yield break; }
		AdoptSession(reply);
	}

	public void EnsureAccount(Action<string> callback)
	{
		Enqueue(EnsureAccountWithProgress(callback), callback);
	}

	private IEnumerator EnsureAccountWithProgress(Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null) yield return RefreshProgress();
		callback?.Invoke(error);
	}

	// RefreshProgress makes the server the source of truth for the menu level.
	private IEnumerator RefreshProgress()
	{
		yield return MigrateLegacySkinEntitlements();
		if (error != null) yield break;
		string payload = null;
		yield return AccountRequest("GET", "/me", null, true, text => payload = text);
		if (error != null) yield break;
		Response reply = ParseResponse(payload);
		if (reply?.player == null || reply.wallet == null || reply.skins == null) { error = "Invalid progress response"; yield break; }
		CurrentPlayer = reply.player;
		if (!string.IsNullOrEmpty(reply.player.display_name) && Settings.PlayerName != reply.player.display_name)
		{
			saved.registration_name = reply.player.display_name;
			saved.registration_name_saved = true;
			Settings.PlayerName = reply.player.display_name;
			Settings.FinishSetting();
			PlayfabAuth.DisplayName = reply.player.display_name;
		}
		RunActive = reply.active_run;
		Inventory.PlayerRank = reply.player.player_rank;
		Inventory.LotteryMachineLevelMax = reply.player.slot_machine_level;
		PlayerPrefs.SetInt("LotteryMachineLevelMax", Inventory.LotteryMachineLevelMax);
		ApplyWallet(reply.wallet);
		ApplySkins(reply.skins);
		PlayFabInventory.ApplyInventorySnapshot(reply.inventory ?? Array.Empty<InventoryItem>());
		PlayFabInventory.OnInventoryUpdated.Invoke();
		saved.server_cleared_level = reply.player.cleared_level;
		GamePlayManager.SetClearedLevel(reply.player.cleared_level);
		Save();
		NotifyAccountChanged();
	}

	public void RefreshAccountState(Action<string> callback)
	{
		Enqueue(RefreshAccountStateJob(callback), callback);
	}

	private IEnumerator RefreshAccountStateJob(Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null) yield return SyncSlot();
		if (error == null) yield return RefreshProgress();
		callback?.Invoke(error);
	}

	private IEnumerator MigrateLegacySkinEntitlements()
	{
		string migrationKey = "RankedSkinEntitlementsMigrated:" + (AccountId ?? string.Empty);
		if (string.IsNullOrEmpty(AccountId) || PlayerPrefs.GetInt(migrationKey, 0) == 1) yield break;
		GorillaSkinAsset[] assets = GorillaSkinAssets.Instance.gorillaSkinsAsset;
		foreach (GorillaSkinAsset asset in assets)
		{
			if (asset == null || asset.id < 1) continue;
			GorillaData data = GorillaSkinManager.FindDataById(asset.id);
			if (data == null || data.Level < 1) continue;
			string source;
			int value;
			switch (asset.getWay)
			{
			case GorillaGetWay.RewardedAd:
				source = "rewarded_ad";
				value = 0;
				break;
			case GorillaGetWay.Level:
				source = "level";
				value = GamePlayManager.StageLevel;
				break;
			case GorillaGetWay.Score:
				source = "score";
				value = Mathf.RoundToInt(Mathf.Max(Score.BestScore, Score.GetScore()));
				break;
			default:
				continue;
			}
			string payload = null;
			yield return AccountRequest("POST", "/skins/claim",
				new SkinClaimRequest { kind = "gorilla", item_id = asset.id, source = source, value = value }, true, text => payload = text);
			if (error != null)
			{
				bool transient = status == 0 || status >= 500;
				Debug.LogWarning("Could not migrate gorilla " + asset.id + ": " + error);
				error = null;
				response = null;
				status = 0;
				if (transient) yield break;
			}
		}
		PlayerPrefs.SetInt(migrationKey, 1);
		PlayerPrefs.Save();
	}

	private static void ApplyWallet(Wallet wallet)
	{
		if (wallet?.gold == null || wallet.diamond == null || wallet.banana == null) return;
		Inventory.Gold.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(wallet.gold.@base, wallet.gold.k_power));
		Inventory.Diamond.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(wallet.diamond.@base, wallet.diamond.k_power));
		Inventory.BananaValue.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(wallet.banana.@base, wallet.banana.k_power));
	}

	private static void ApplySkins(SkinState state)
	{
		if (state?.owned == null) return;
		GorillaSkinDataController.Instance.ApplyAuthoritative(state.owned);
		GorillaWing.ApplyAuthoritative(state.owned, state.selected_wing_id);
		if (GorillaSkinManager.CheckHaving(state.selected_skin_id)) GorillaSkinManager.ChangeSelectedCharacter(state.selected_skin_id);
	}

	public void SelectSkin(string kind, int itemId, Action<string> callback)
	{
		Enqueue(SelectSkinJob(kind, itemId, callback), callback);
	}

	private IEnumerator SelectSkinJob(string kind, int itemId, Action<string> callback)
	{
		yield return EnsureAccountJob();
		string payload = null;
		if (error == null) yield return AccountRequest("POST", "/skins/select", new SkinSelectRequest { kind = kind, item_id = itemId }, true, text => payload = text);
		if (error == null)
		{
			Response reply = ParseResponse(payload);
			if (reply?.skins?.owned == null) error = "Invalid skin selection response";
			else ApplySkins(reply.skins);
		}
		callback?.Invoke(error);
	}

	public void ClaimSkin(string kind, int itemId, string source, int value, Action<string> callback)
	{
		Enqueue(ClaimSkinJob(kind, itemId, source, value, callback), callback);
	}

	private IEnumerator ClaimSkinJob(string kind, int itemId, string source, int value, Action<string> callback)
	{
		yield return EnsureAccountJob();
		string payload = null;
		if (error == null) yield return AccountRequest("POST", "/skins/claim",
			new SkinClaimRequest { kind = kind, item_id = itemId, source = source, value = value }, true, text => payload = text);
		if (error == null)
		{
			Response reply = ParseResponse(payload);
			if (reply?.skins?.owned == null) error = "Invalid skin claim response";
			else ApplySkins(reply.skins);
		}
		callback?.Invoke(error);
	}

	public void UpgradeSkin(int itemId, Action<SkinUpgradeResponse, string> callback)
	{
		Enqueue(UpgradeSkinJob(itemId, callback), failure => callback(null, failure));
	}

	private IEnumerator UpgradeSkinJob(int itemId, Action<SkinUpgradeResponse, string> callback)
	{
		yield return EnsureAccountJob();
		if (error != null) { callback(null, error); yield break; }
		if (saved.pending_skin_upgrade != null) itemId = saved.pending_skin_upgrade.item_id;
		else
		{
			saved.pending_skin_upgrade = new SkinUpgradeRequest { item_id = itemId, idempotency_key = Secret() };
			Save();
		}
		string payload = null;
		yield return AccountRequest("POST", "/skins/upgrade", saved.pending_skin_upgrade, true, text => payload = text);
		SkinUpgradeResponse reply = null;
		try { reply = JsonUtility.FromJson<SkinUpgradeResponse>(payload); }
		catch (Exception) { reply = null; }
		if (error == null && (reply?.skins?.owned == null || reply.old_level < 1 || reply.new_level < 1)) error = "Invalid skin upgrade response";
		if (error == null || (reply?.error != null && (status == 400 || status == 403 || status == 404 || status == 409 || status == 410)))
		{
			saved.pending_skin_upgrade = null;
			Save();
		}
		if (error == null) ApplySkins(reply.skins);
		callback(error == null ? reply : null, error);
	}

	public void DrawGatcha(int count, Action<GatchaResponse, string> callback)
	{
		Enqueue(DrawGatchaJob(count, callback), failure => callback(null, failure));
	}

	private IEnumerator DrawGatchaJob(int count, Action<GatchaResponse, string> callback)
	{
		yield return EnsureAccountJob();
		if (error != null) { callback(null, error); yield break; }
		if (count < 1 || count > 10) { callback(null, "Invalid draw count"); yield break; }
		if (saved.pending_gatcha != null) count = saved.pending_gatcha.count;
		if (saved.pending_gatcha == null)
		{
			saved.pending_gatcha = new GatchaRequest { count = count, idempotency_key = Secret() };
			Save();
		}
		string payload = null;
		yield return AccountRequest("POST", "/gatcha/draw", saved.pending_gatcha, true, text => payload = text);
		GatchaResponse reply = null;
		try { reply = JsonUtility.FromJson<GatchaResponse>(payload); }
		catch (Exception) { reply = null; }
		if (error == null && (reply?.results == null || reply.results.Length != count || reply.wallet == null || reply.skins?.owned == null)) error = "Invalid gatcha response";
		if (error == null || (reply?.error != null && (status == 400 || status == 403 || status == 404 || status == 409 || status == 410)))
		{
			saved.pending_gatcha = null;
			Save();
		}
		if (error == null)
		{
			ApplyWallet(reply.wallet);
			ApplySkins(reply.skins);
		}
		callback(error == null ? reply : null, error);
	}

	public void SpinSlot(int grade, Action<SlotSpinResponse, string> callback)
	{
		Enqueue(SpinSlotJob(grade, callback), failure => callback(null, failure));
	}

	private IEnumerator SpinSlotJob(int grade, Action<SlotSpinResponse, string> callback)
	{
		yield return EnsureAccountJob();
		if (error != null) { callback(null, error); yield break; }
		if (grade < 0 || grade > 100) { callback(null, "Invalid slot grade"); yield break; }
		if (saved.pending_slot_spin != null) grade = saved.pending_slot_spin.grade;
		else
		{
			saved.pending_slot_spin = new SlotSpinRequest { grade = grade, idempotency_key = Secret() };
			Save();
		}
		string payload = null;
		yield return AccountRequest("POST", "/slot/spin", saved.pending_slot_spin, true, text => payload = text);
		SlotSpinResponse reply = null;
		try { reply = JsonUtility.FromJson<SlotSpinResponse>(payload); }
		catch (Exception) { reply = null; }
		if (error == null && (reply?.reels == null || reply.reels.Length != 3 || reply.wallet == null)) error = "Invalid slot response";
		if (error == null || (reply?.error != null && (status == 400 || status == 403 || status == 404 || status == 409 || status == 410)))
		{
			saved.pending_slot_spin = null;
			Save();
		}
		if (error == null) ApplyWallet(reply.wallet);
		callback(error == null ? reply : null, error);
	}

	public void SubmitEndlessScore(int score, Action<string> callback)
	{
		Enqueue(SubmitEndlessScoreJob(score, callback), callback);
	}

	// The casino chest pays out from the server's draw, so the reward survives a
	// wallet refresh; a pending claim is replayed after a reconnect.
	public void ClaimSlotChest(int rarity, Action<SlotChestResponse, string> callback)
	{
		Enqueue(ClaimSlotChestJob(rarity, callback), failure => callback(null, failure));
	}

	private IEnumerator ClaimSlotChestJob(int rarity, Action<SlotChestResponse, string> callback)
	{
		yield return EnsureAccountJob();
		if (error != null) { callback(null, error); yield break; }
		if (rarity < 0 || rarity > 2) { callback(null, "Invalid chest rarity"); yield break; }
		if (saved.pending_slot_chest != null) rarity = saved.pending_slot_chest.rarity;
		else
		{
			saved.pending_slot_chest = new SlotChestRequest { rarity = rarity, idempotency_key = Secret() };
			Save();
		}
		string payload = null;
		yield return AccountRequest("POST", "/slot/chest", saved.pending_slot_chest, true, text => payload = text);
		SlotChestResponse reply = null;
		try { reply = JsonUtility.FromJson<SlotChestResponse>(payload); }
		catch (Exception) { reply = null; }
		if (error == null && reply?.wallet == null) error = "Invalid chest response";
		if (error == null || (reply?.error != null && (status == 400 || status == 403 || status == 404 || status == 409 || status == 410)))
		{
			saved.pending_slot_chest = null;
			Save();
		}
		if (error == null) ApplyWallet(reply.wallet);
		callback(error == null ? reply : null, error);
	}

	private IEnumerator SubmitEndlessScoreJob(int score, Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null)
		{
			string payload = null;
			yield return AccountRequest("POST", "/stats/endless",
				new EndlessScoreRequest { score = Mathf.Max(0, score), idempotency_key = Secret() }, true, text => payload = text);
			if (error == null)
			{
				response = ParseResponse(payload);
				NoteEarnedChest();
				yield return RefreshProgress();
			}
		}
		callback?.Invoke(error);
	}

	public void SubmitSlotProgress(int level, Action<string> callback)
	{
		saved.pending_slot_level = Mathf.Max(saved.pending_slot_level, Mathf.Clamp(level, 0, 100));
		Save();
		Enqueue(SubmitSlotProgressJob(level, callback), callback);
	}

	// Banana Rush has no validated run, so its pickups are committed here or the
	// next authoritative wallet refresh erases them.
	public void ClaimBananaPickups(int bananas, Action<string> callback)
	{
		if (bananas <= 0) { callback?.Invoke(null); return; }
		if (saved.pending_bananas == null)
		{
			saved.pending_bananas = new BananaClaimRequest { bananas = Mathf.Clamp(bananas, 1, 100000), idempotency_key = Secret() };
			Save();
		}
		Enqueue(ClaimBananaPickupsJob(callback), callback);
	}

	private IEnumerator ClaimBananaPickupsJob(Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null && saved.pending_bananas != null)
		{
			string payload = null;
			yield return AccountRequest("POST", "/runs/bananas", saved.pending_bananas, true, text => payload = text);
			bool definitive = status == 400 || status == 403 || status == 404 || status == 409 || status == 410;
			if (error == null || definitive)
			{
				saved.pending_bananas = null;
				Save();
			}
			if (error == null)
			{
				Response reply = ParseResponse(payload);
				if (reply?.wallet != null)
				{
					ApplyWallet(reply.wallet);
					NotifyAccountChanged();
				}
			}
		}
		callback?.Invoke(error);
	}

	// A lottery CoinValue prize grows the server-owned banana multiplier; without
	// this commit the next wallet snapshot clamps the display back down.
	public void ClaimBananaValue(GR_InfiniCoin.InfiniCoin amount, Action<string> callback)
	{
		if (amount == null || amount.baseValue <= 0) { callback?.Invoke(null); return; }
		if (saved.pending_banana_value == null)
		{
			saved.pending_banana_value = new BananaValueClaimRequest
			{
				value = new WalletValue { @base = amount.baseValue, k_power = amount.kPower },
				idempotency_key = Secret()
			};
			Save();
		}
		Enqueue(ClaimBananaValueJob(callback), callback);
	}

	private IEnumerator ClaimBananaValueJob(Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null && saved.pending_banana_value != null)
		{
			string payload = null;
			yield return AccountRequest("POST", "/wallet/banana-value", saved.pending_banana_value, true, text => payload = text);
			bool definitive = status == 400 || status == 403 || status == 404 || status == 409 || status == 410;
			if (error == null || definitive)
			{
				saved.pending_banana_value = null;
				Save();
			}
			if (error == null)
			{
				Response reply = ParseResponse(payload);
				if (reply?.wallet != null)
				{
					ApplyWallet(reply.wallet);
					NotifyAccountChanged();
				}
			}
		}
		callback?.Invoke(error);
	}

	private IEnumerator SubmitSlotProgressJob(int level, Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null) yield return SyncSlot();
		if (error == null) yield return RefreshProgress();
		callback?.Invoke(error);
	}

	private IEnumerator SyncSlot()
	{
		if (saved.pending_slot_level <= 0) yield break;
		int level = saved.pending_slot_level;
		yield return AccountRequest("POST", "/stats/slot",
			new SlotProgressRequest { level = level, idempotency_key = Secret() }, true, null);
		if (error == null && saved.pending_slot_level <= level)
		{
			saved.pending_slot_level = 0;
			Save();
		}
	}

	public void Login(string username, string password, Action<string> callback)
	{
		Enqueue(LoginJob(username, password, callback), callback);
	}

	private IEnumerator LoginJob(string username, string password, Action<string> callback)
	{
		int generation = accountGeneration;
		string payload = null;
		yield return RequestWithToken("POST", "/auth/login",
			new LoginRequest { username = username, password = password }, null, text => payload = text);
		if (generation != accountGeneration) { callback?.Invoke("Account changed"); yield break; }
		if (error == null)
		{
			AccountResponse reply = ParseAccount(payload);
			if (reply?.tokens == null || reply.account == null) error = "Invalid sign-in response";
			else AdoptLoginSession(reply);
		}
		if (error == null) yield return RefreshProgress();
		callback?.Invoke(error);
	}

	public void LoginPasskey(Action<string> callback)
	{
		Enqueue(LoginPasskeyJob(callback), callback);
	}

	private IEnumerator LoginPasskeyJob(Action<string> callback)
	{
		if (!FgAccountForm.PasskeysSupported)
		{
			callback?.Invoke("Passkeys require a supported browser");
			yield break;
		}
		int generation = accountGeneration;
		string payload = null;
		yield return RequestWithToken("POST", "/auth/passkey/begin", new { }, null, text => payload = text);
		if (generation != accountGeneration) { callback?.Invoke("Account changed"); yield break; }
		if (error == null)
		{
			bool complete = false;
			string credentialRequest = null;
			FgAccountForm.PerformPasskey(payload, false, (requestJson, failure) =>
			{
				credentialRequest = requestJson;
				error = failure;
				complete = true;
			});
			yield return new WaitUntil(() => complete);
			if (error == null)
			{
				payload = null;
				yield return RequestWithToken("POST", "/auth/passkey", credentialRequest, null, text => payload = text);
				AccountResponse reply = error == null ? ParseAccount(payload) : null;
				if (error == null && (reply?.tokens == null || reply.account == null)) error = "Invalid passkey response";
				else if (error == null) AdoptLoginSession(reply);
			}
		}
		if (error == null) yield return RefreshProgress();
		callback?.Invoke(error);
	}

	private void AdoptLoginSession(AccountResponse reply)
	{
		// Signing in adopts a different account, so local progress must not leak across.
		saved.server_cleared_level = -1;
		saved.pending_inventory_refresh = false;
		saved.pending_consume = null;
		saved.pending_open = null;
		saved.pending_gatcha = null;
		saved.pending_skin_upgrade = null;
		saved.pending_slot_spin = null;
		saved.pending_slot_level = 0;
		if (saved.pending_segments == null) saved.pending_segments = new List<PendingSegment>();
		else saved.pending_segments.Clear();
		AdoptSession(reply);
	}

	public void AddPasskey(Action<string> callback)
	{
		Enqueue(AddPasskeyJob(callback), callback);
	}

	private IEnumerator AddPasskeyJob(Action<string> callback)
	{
		if (!FgAccountForm.PasskeysSupported)
		{
			callback?.Invoke("Passkeys require a supported browser");
			yield break;
		}
		string challengeJson = null;
		yield return AccountRequest("POST", "/account/passkeys/begin", null, true, text => challengeJson = text);
		if (error == null)
		{
			PasskeyChallenge challenge = JsonUtility.FromJson<PasskeyChallenge>(challengeJson);
			if (string.IsNullOrEmpty(challenge?.ceremony_id)) error = "Invalid passkey enrollment response";
			else
			{
				bool complete = false;
				string credentialRequest = null;
				FgAccountForm.PerformPasskey(challengeJson, true, (requestJson, failure) =>
				{
					credentialRequest = requestJson;
					error = failure;
					complete = true;
				});
				yield return new WaitUntil(() => complete);
				if (error == null && !string.IsNullOrEmpty(credentialRequest))
				{
					yield return AccountRequest("POST", "/account/passkeys/finish", credentialRequest, true, null);
				}
			}
		}
		callback?.Invoke(error);
	}

	public void ListAccountPasskeys(Action<AccountPasskey[], string> callback)
	{
		Enqueue(ListAccountPasskeysJob(callback), failure => callback(null, failure));
	}

	private IEnumerator ListAccountPasskeysJob(Action<AccountPasskey[], string> callback)
	{
		string payload = null;
		yield return AccountRequest("GET", "/account/passkeys", null, true, text => payload = text);
		PasskeysResponse reply = null;
		if (error == null)
		{
			try { reply = JsonUtility.FromJson<PasskeysResponse>(payload); }
			catch (Exception) { reply = null; }
			if (reply?.passkeys == null) error = "Invalid passkeys response";
		}
		callback(error == null ? reply.passkeys : null, error);
	}

	public void RenamePasskey(string credentialId, string name, Action<string> callback)
	{
		name = (name ?? string.Empty).Trim();
		if (name.Length < 1 || name.Length > 32)
		{
			callback?.Invoke("Passkey name must be 1 to 32 characters");
			return;
		}
		Enqueue(AccountRequestJob("PATCH", "/account/passkeys/" + Uri.EscapeDataString(credentialId), new PasskeyNameRequest { name = name }, callback), callback);
	}

	public void DeletePasskey(string credentialId, Action<string> callback)
	{
		Enqueue(AccountRequestJob("DELETE", "/account/passkeys/" + Uri.EscapeDataString(credentialId), null, callback), callback);
	}

	private IEnumerator AccountRequestJob(string method, string path, object body, Action<string> callback)
	{
		if (string.IsNullOrEmpty(path))
		{
			callback?.Invoke("Invalid passkey");
			yield break;
		}
		yield return AccountRequest(method, path, body, true, null);
		callback?.Invoke(error);
	}

	public void ClaimAccount(string username, string password, Action<string> callback)
	{
		Enqueue(ClaimJob(username, password, callback), callback);
	}

	private IEnumerator ClaimJob(string username, string password, Action<string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null)
		{
			string payload = null;
			yield return AccountRequest("POST", "/account/claim",
				new ClaimRequest { username = username, password = password }, true, text => payload = text);
			if (error == null)
			{
				AccountResponse reply = ParseAccount(payload);
				if (reply?.account == null) error = "Invalid claim response";
				else AdoptSession(reply);
			}
		}
		callback?.Invoke(error);
	}

	public void ChangePassword(string currentPassword, string newPassword, Action<string> callback)
	{
		Enqueue(ChangePasswordJob(currentPassword, newPassword, callback), callback);
	}

	private IEnumerator ChangePasswordJob(string currentPassword, string newPassword, Action<string> callback)
	{
		string payload = null;
		yield return AccountRequest("POST", "/account/password",
			new PasswordRequest { current_password = currentPassword, new_password = newPassword }, true, text => payload = text);
		if (error == null)
		{
			AccountResponse reply = ParseAccount(payload);
			// The server signs every other device out and reissues this one.
			if (reply?.tokens != null) AdoptSession(reply);
		}
		callback?.Invoke(error);
	}

	public void RenameAccount(string displayName, Action<string> callback)
	{
		Enqueue(RenameAccountJob(displayName, callback), callback);
	}

	private IEnumerator RenameAccountJob(string displayName, Action<string> callback)
	{
		displayName = (displayName ?? string.Empty).Trim();
		if (displayName.Length < 1 || displayName.Length > 32)
		{
			callback?.Invoke("Display name must be 1 to 32 characters");
			yield break;
		}
		string payload = null;
		yield return AccountRequest("PATCH", "/account",
			new DisplayNameRequest { display_name = displayName }, true, text => payload = text);
		if (error == null)
		{
			AccountResponse reply = ParseAccount(payload);
			if (reply?.account == null) error = "Invalid account response";
			else
			{
				if (CurrentPlayer != null) CurrentPlayer.display_name = reply.account.display_name;
				Settings.PlayerName = reply.account.display_name;
				Settings.FinishSetting();
				PlayfabAuth.DisplayName = reply.account.display_name;
				AdoptSession(reply);
			}
		}
		callback?.Invoke(error);
	}

	public void RenameUsername(string username, Action<string> callback)
	{
		Enqueue(RenameUsernameJob(username, callback), callback);
	}

	private IEnumerator RenameUsernameJob(string username, Action<string> callback)
	{
		username = (username ?? string.Empty).Trim().ToLowerInvariant();
		if (username.Length < 3 || username.Length > 20)
		{
			callback?.Invoke("Username must be 3 to 20 characters");
			yield break;
		}
		string payload = null;
		yield return AccountRequest("PATCH", "/account/username",
			new UsernameRequest { username = username }, true, text => payload = text);
		if (error == null)
		{
			AccountResponse reply = ParseAccount(payload);
			if (reply?.account == null) error = "Invalid account response";
			else AdoptSession(reply);
		}
		callback?.Invoke(error);
	}

	public void ListAccountSessions(Action<AccountSession[], string> callback)
	{
		Enqueue(ListAccountSessionsJob(callback), failure => callback(null, failure));
	}

	private IEnumerator ListAccountSessionsJob(Action<AccountSession[], string> callback)
	{
		string payload = null;
		yield return AccountRequest("GET", "/account/sessions", null, true, text => payload = text);
		SessionsResponse reply = null;
		if (error == null)
		{
			try { reply = JsonUtility.FromJson<SessionsResponse>(payload); }
			catch (Exception) { reply = null; }
			if (reply?.sessions == null) error = "Invalid sessions response";
		}
		callback(error == null ? reply.sessions : null, error);
	}

	public void SignOutSession(string sessionId, bool current, Action<string> callback)
	{
		string bearer = current ? saved.access_token : null;
		if (current) ClearLocalAccount();
		Enqueue(SignOutSessionJob(sessionId, current, bearer, callback), callback);
	}

	private IEnumerator SignOutSessionJob(string sessionId, bool current, string bearer, Action<string> callback)
	{
		if (string.IsNullOrEmpty(sessionId))
		{
			callback?.Invoke("Invalid session");
			yield break;
		}
		if (current)
		{
			yield return RequestWithToken("DELETE", "/account/sessions/" + Uri.EscapeDataString(sessionId), null, bearer, null);
			error = null;
			callback?.Invoke(null);
			yield break;
		}
		yield return AccountRequest("DELETE", "/account/sessions/" + Uri.EscapeDataString(sessionId), null, true, null);
		callback?.Invoke(error);
	}

	public void SignOutAll(Action<string> callback)
	{
		string bearer = saved.access_token;
		ClearLocalAccount();
		Enqueue(SignOutAllJob(bearer, callback), callback);
	}

	private IEnumerator SignOutAllJob(string bearer, Action<string> callback)
	{
		if (!string.IsNullOrEmpty(bearer)) yield return RequestWithToken("POST", "/auth/logout-all", "{}", bearer, null);
		error = null;
		callback?.Invoke(null);
	}

	public void DeleteAccount(Action<string> callback)
	{
		Enqueue(DeleteAccountJob(callback), callback);
	}

	private IEnumerator DeleteAccountJob(Action<string> callback)
	{
		yield return AccountRequest("DELETE", "/account", null, true, null);
		if (error == null) ClearLocalAccount();
		callback?.Invoke(error);
	}

	public void SignOut(Action<string> callback)
	{
		string bearer = saved.access_token;
		ClearLocalAccount();
		Enqueue(SignOutJob(bearer, callback), callback);
	}

	private IEnumerator SignOutJob(string bearer, Action<string> callback)
	{
		if (!string.IsNullOrEmpty(bearer)) yield return RequestWithToken("POST", "/auth/logout", "{}", bearer, null);
		// Revocation is best effort; the local session was already destroyed synchronously.
		error = null;
		callback?.Invoke(null);
	}

	private void ClearLocalAccount()
	{
		string installName = InstallName();
		accountGeneration++;
		saved.registration_key = null;
		saved.registration_name = installName;
		saved.registration_name_saved = true;
		saved.token = null;
		saved.access_token = null;
		saved.refresh_token = null;
		saved.account_id = null;
		saved.account_created_at = null;
		saved.username = null;
		saved.is_anonymous = true;
		saved.server_cleared_level = 0;
		saved.pending_inventory_refresh = false;
		saved.pending_consume = null;
		saved.pending_open = null;
		saved.pending_gatcha = null;
		saved.pending_skin_upgrade = null;
		saved.pending_slot_spin = null;
		saved.pending_slot_level = 0;
		if (saved.pending_segments == null) saved.pending_segments = new List<PendingSegment>();
		else saved.pending_segments.Clear();
		CurrentPlayer = null;
		Settings.PlayerName = installName;
		Settings.FinishSetting();
		PlayfabAuth.DisplayName = installName;
		Inventory.PlayerRank = -1;
		Inventory.Gold.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(0));
		Inventory.Diamond.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(0));
		Inventory.BananaValue.SetAuthoritative(new GR_InfiniCoin.InfiniCoin(0));
		Inventory.LotteryMachineLevelMax = 0;
		PlayerPrefs.SetInt("LotteryMachineLevelMax", 0);
		PlayFabInventory.ApplyInventorySnapshot(Array.Empty<InventoryItem>());
		PlayFabInventory.OnInventoryUpdated.Invoke();
		SkinItem[] defaults =
		{
			new SkinItem { kind = "gorilla", item_id = 0, level = 1, candy = 0 },
			new SkinItem { kind = "wing", item_id = 0, level = 1, candy = 0 }
		};
		GorillaSkinDataController.Instance.ApplyAuthoritative(defaults);
		GorillaWing.ApplyAuthoritative(defaults, 0);
		GorillaSkinManager.ChangeSelectedCharacter(0);
		GamePlayManager.SetClearedLevel(0);
		GamePlayManager.SetStageLevel(1);
		Save();
		NotifyAccountChanged();
	}

	// ---- GorillaEye run transport ----------------------------------------------

	public void StartRun(int level, Action<RunChallenge, string> callback)
	{
		Enqueue(StartRunJob(level, callback), failure => callback(null, failure));
	}

	private IEnumerator StartRunJob(int level, Action<RunChallenge, string> callback)
	{
		yield return EnsureAccountJob();
		if (error == null)
		{
			// A level can be selected while the initial account refresh is still in
			// flight, leaving StageLevel based on stale local progress. Re-read the
			// server-owned value immediately before starting and submit only its next
			// uncleared level. This keeps strict sequential validation without making
			// the player recover from a client/server cache mismatch manually.
			yield return RefreshProgress();
			if (error == null)
			{
				level = ServerClearedLevel + 1;
				GamePlayManager.SetStageLevel(level);
			}
		}
		RunChallenge challenge = null;
		if (error == null)
		{
			string payload = null;
			yield return AccountRequest("POST", "/runs/start",
				new RunStartRequest { mode = "level", level = level }, true, text => payload = text);
			if (error == null)
			{
				try { challenge = JsonUtility.FromJson<RunChallenge>(payload); }
				catch (Exception) { challenge = null; }
				if (challenge == null || string.IsNullOrEmpty(challenge.run_id)) error = "Invalid run challenge";
				else
				{
					RunActive = false;
				}
			}
		}
		callback(error == null ? challenge : null, error);
	}

	// QueueSegment persists the trace before sending, so a lost reply or a closed
	// tab does not discard play the server has not yet seen.
	public void QueueSegment(string runId, int index, string inputs, string clientState, bool final, string bananaPicks)
	{
		if (string.IsNullOrEmpty(runId) || (!final && string.IsNullOrEmpty(inputs))) return;
		if (final)
		{
			SettlementPending = true;
			NotifyAccountChanged();
		}
		if (saved.pending_segments.Count >= MaxQueuedSegments)
		{
			Debug.LogWarning("GorillaEye segment queue full; dropping run");
			saved.pending_segments.Clear();
			Save();
			return;
		}
		saved.pending_segments.Add(new PendingSegment
		{
			run_id = runId,
			index = index,
			inputs = inputs,
			client_state = clientState,
			final = final,
			banana_picks = string.IsNullOrEmpty(bananaPicks) ? "[]" : bananaPicks
		});
		Save();
		Enqueue(FlushSegmentsJob(null), null);
	}

	public void FlushSegments(Action<string> callback) { Enqueue(FlushSegmentsJob(callback), callback); }

	private IEnumerator FlushSegmentsJob(Action<string> callback)
	{
		while (saved.pending_segments.Count > 0)
		{
			PendingSegment segment = saved.pending_segments[0];
			string body = "{\"index\":" + segment.index +
				",\"inputs\":\"" + segment.inputs + "\"" +
				",\"client_state\":" + segment.client_state +
				",\"final\":" + (segment.final ? "true" : "false") +
				",\"banana_picks\":" + (string.IsNullOrEmpty(segment.banana_picks) ? "[]" : segment.banana_picks) + "}";
			string payload = null;
			yield return AccountRequest("POST", "/runs/" + segment.run_id + "/segments", body, true, text => payload = text);

			if (error != null)
			{
				// A rejected or settled run will never accept this trace; drop the
				// whole run rather than retrying it forever.
				if (status == 400 || status == 404 || status == 409)
				{
					DropRun(segment.run_id);
					Response parsed = null;
					try { parsed = ParseResponse(payload); } catch (Exception) { }
					ReportRejection(parsed?.error?.code);
					error = null;
					continue;
				}
				break;
			}

			SegmentVerdict verdict = null;
			try { verdict = JsonUtility.FromJson<SegmentVerdict>(payload); }
			catch (Exception) { verdict = null; }

			saved.pending_segments.RemoveAt(0);
			Save();

			if (verdict != null && !verdict.accepted)
			{
				DropRun(segment.run_id);
				ReportRejection(verdict.reason);
				continue;
			}
			if (verdict != null && verdict.settled)
			{
				if (verdict.player != null && !string.IsNullOrEmpty(verdict.player.id))
				{
					CurrentPlayer = verdict.player;
					Inventory.PlayerRank = verdict.player.player_rank;
					saved.server_cleared_level = verdict.player.cleared_level;
					GamePlayManager.SetClearedLevel(verdict.player.cleared_level);
					ApplyWallet(verdict.wallet);
					Save();
					NotifyAccountChanged();
				}
				else
				{
					yield return RefreshProgress();
					if (error != null) break;
				}
				if (verdict.server_state != null && verdict.server_state.cleared)
				{
					GamePlayManager.SetStageLevel(ServerClearedLevel + 1);
				}
			}
		}
		if (SettlementPending && saved.pending_segments.Count == 0)
		{
			SettlementPending = false;
			NotifyAccountChanged();
		}
		callback?.Invoke(error);
	}

	private void DropRun(string runId)
	{
		saved.pending_segments.RemoveAll(segment => segment.run_id == runId);
		Save();
	}

	private static void ReportRejection(string reason)
	{
		if (string.IsNullOrEmpty(reason)) return;
		// The run already counted; a late duplicate submission is not a player-facing failure.
		if (reason == "run_settled") return;
		if (GorillaEyeRecorder.Instance != null) GorillaEyeRecorder.Instance.OnRejected(reason);
		GorillaEye.FlushDiagnostics(reason);
		// A rejected run is silently discarded otherwise, so a cleared level just
		// never counts and the player has no idea why.
		Debug.LogWarning("GorillaEye run rejected: " + reason);
		if (Application.isPlaying) PopupUI.ShowToast("Run not counted: " + reason);
		// The server detected a death the client's physics did not render. Driving the
		// real death now stops the player pouring ticks into a run that will not count.
		if (reason == "death_detected" && Application.isPlaying && GamePlayManager.Instance != null &&
			(GamePlayManager.CurrentState == GameState.PlayingLevelMode || GamePlayManager.CurrentState == GameState.PlayingEndless))
		{
			GamePlayManager.Instance.GameOver();
		}
	}
}
