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
	}

	[Serializable] private sealed class AnonymousRequest { public string device_key; }
	[Serializable] private sealed class LoginRequest { public string username; public string password; }
	[Serializable] private sealed class ClaimRequest { public string username; public string password; }
	[Serializable] private sealed class PasswordRequest { public string current_password; public string new_password; }
	[Serializable] private sealed class RefreshRequest { public string refresh_token; }
	[Serializable] private sealed class RunStartRequest { public string mode; public int level; }
	[Serializable] private sealed class SkinSelectRequest { public string kind; public int item_id; }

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
	}

	[Serializable] public sealed class AccountResponse
	{
		public Account account;
		public TokenPair tokens;
		public ApiError error;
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
		public bool accepted;
		public string reason;
		public int next_index;
		public bool settled;
		public ApiError error;
	}

	// Segment traces are large enough that an unbounded queue would grow without
	// limit while offline.
	private const int MaxQueuedSegments = 256;

	public string AccountId => saved?.account_id;
	public string Username => saved?.username;
	public bool IsAnonymous => saved == null || saved.is_anonymous;
	public bool IsSecured => saved != null && !saved.is_anonymous && !string.IsNullOrEmpty(saved.username);
	public bool HasSession => saved != null && !string.IsNullOrEmpty(saved.access_token);
	// -1 until the server has told us; callers must show a pending state, not zero.
	public int ServerClearedLevel => saved?.server_cleared_level ?? -1;
	public string DeviceKey => saved?.registration_key;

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
		error = null;
		response = null;
		status = 0;
		UnityEngine.Networking.UnityWebRequest request = null;
		UnityEngine.Networking.UnityWebRequestAsyncOperation operation = null;
		try
		{
			request = new UnityEngine.Networking.UnityWebRequest(endpointV2 + path, method);
			request.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
			request.timeout = 15;
			request.redirectLimit = 0;
			if (body != null)
			{
				string json = body is string ? (string)body : JsonUtility.ToJson(body);
				request.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
				request.SetRequestHeader("Content-Type", "application/json");
			}
			if (!string.IsNullOrEmpty(bearer)) request.SetRequestHeader("Authorization", "Bearer " + bearer);
			operation = request.SendWebRequest();
		}
		catch (Exception) { error = "Cannot connect to ranked service"; }
		if (operation != null) yield return operation;
		if (request == null) yield break;
		using (request)
		{
			if (error != null) yield break;
			status = request.responseCode;
			string text = null;
			try { text = request.downloadHandler.text; }
			catch (Exception) { text = null; }
			raw?.Invoke(text);
			if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success || status < 200 || status >= 300)
			{
				ApiError problem = null;
				try { problem = ParseResponse(text)?.error; }
				catch (Exception) { problem = null; }
				error = problem?.message ?? "Ranked service unavailable";
			}
		}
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
		yield return RawRequest(method, path, body, authenticated, raw);
		if (error == null || status != 401 || !authenticated) yield break;

		yield return RefreshSession();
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
			saved.username = reply.account.username;
			saved.is_anonymous = reply.account.is_anonymous;
			if (!string.IsNullOrEmpty(reply.account.display_name))
			{
				saved.registration_name = reply.account.display_name;
				saved.registration_name_saved = true;
			}
		}
		Save();
		NotifyAccountChanged();
	}

	private IEnumerator RefreshSession()
	{
		if (string.IsNullOrEmpty(saved.refresh_token))
		{
			error = "No session to refresh";
			yield break;
		}
		string payload = null;
		yield return RequestWithToken("POST", "/auth/refresh",
			new RefreshRequest { refresh_token = saved.refresh_token }, null, text => payload = text);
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
		if (HasSession) yield break;
		string payload = null;
		yield return RequestWithToken("POST", "/accounts/anonymous",
			new AnonymousRequest { device_key = DeviceKeyOrNew() }, null, text => payload = text);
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
		string payload = null;
		yield return AccountRequest("GET", "/me", null, true, text => payload = text);
		if (error != null) yield break;
		Response reply = ParseResponse(payload);
		if (reply?.player == null || reply.wallet == null || reply.skins == null) { error = "Invalid progress response"; yield break; }
		CurrentPlayer = reply.player;
		Inventory.PlayerRank = reply.player.player_rank;
		ApplyWallet(reply.wallet);
		ApplySkins(reply.skins);
		saved.server_cleared_level = reply.player.cleared_level;
		Save();
		NotifyAccountChanged();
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

	// The legacy /stats/level writes to bbolt, which /me2 never reads, so clears
	// have to be submitted through the account system to move real progress.
	private IEnumerator SubmitPendingLevel()
	{
		if (saved.pending_level <= 0) yield break;
		int level = saved.pending_level;
		string payload = null;
		yield return AccountRequest("POST", "/stats/level", new LevelRequest { level = level }, true, text => payload = text);
		if (error != null)
		{
			if (DefinitiveRejection()) { saved.pending_level = 0; Save(); }
			yield break;
		}
		Response reply = ParseResponse(payload);
		if (reply?.player == null || reply.player.cleared_level < level) { error = "Invalid level stat acknowledgment"; yield break; }
		CurrentPlayer = reply.player;
		Inventory.PlayerRank = reply.player.player_rank;
		saved.server_cleared_level = reply.player.cleared_level;
		if (saved.pending_level == level) saved.pending_level = 0;
		Save();
		NotifyAccountChanged();
	}

	private IEnumerator SubmitPendingEndless()
	{
		if (string.IsNullOrEmpty(saved.pending_endless_key)) yield break;
		int score = saved.pending_endless_score;
		string payload = null;
		yield return AccountRequest("POST", "/stats/endless",
			new EndlessRequest { score = score, idempotency_key = saved.pending_endless_key }, true, text => payload = text);
		if (error != null)
		{
			if (DefinitiveRejection()) { saved.pending_endless_key = null; saved.pending_endless_score = 0; Save(); }
			yield break;
		}
		Response reply = ParseResponse(payload);
		if (reply?.player == null || reply.player.endless_best < score) { error = "Invalid endless stat acknowledgment"; yield break; }
		CurrentPlayer = reply.player;
		Inventory.PlayerRank = reply.player.player_rank;
		if (saved.pending_endless_score == score) { saved.pending_endless_key = null; saved.pending_endless_score = 0; }
		Save();
		NotifyAccountChanged();
	}

	private IEnumerator SubmitPendingSlot()
	{
		if (saved.pending_slot_level <= 0) yield break;
		int level = saved.pending_slot_level;
		string payload = null;
		yield return AccountRequest("POST", "/stats/slot", new SlotRequest { level = level }, true, text => payload = text);
		if (error != null)
		{
			if (DefinitiveRejection()) { saved.pending_slot_level = 0; Save(); }
			yield break;
		}
		Response reply = ParseResponse(payload);
		if (reply?.player == null || reply.player.slot_machine_level < level) { error = "Invalid slot stat acknowledgment"; yield break; }
		CurrentPlayer = reply.player;
		Inventory.PlayerRank = reply.player.player_rank;
		if (saved.pending_slot_level == level) saved.pending_slot_level = 0;
		Save();
		NotifyAccountChanged();
	}

	public void Login(string username, string password, Action<string> callback)
	{
		Enqueue(LoginJob(username, password, callback), callback);
	}

	private IEnumerator LoginJob(string username, string password, Action<string> callback)
	{
		string payload = null;
		yield return RequestWithToken("POST", "/auth/login",
			new LoginRequest { username = username, password = password }, null, text => payload = text);
		if (error == null)
		{
			AccountResponse reply = ParseAccount(payload);
			if (reply?.tokens == null || reply.account == null) error = "Invalid sign-in response";
			else
			{
				// Signing in adopts a different account, so local progress must not leak across.
				saved.server_cleared_level = -1;
				saved.pending_segments.Clear();
				AdoptSession(reply);
			}
		}
		if (error == null) yield return RefreshProgress();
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

	public void SignOut(Action<string> callback)
	{
		Enqueue(SignOutJob(callback), callback);
	}

	private IEnumerator SignOutJob(Action<string> callback)
	{
		if (HasSession)
		{
			yield return AccountRequest("POST", "/auth/logout", "{}", true, null);
		}
		// Local state is cleared regardless: a failed logout must not strand the user.
		error = null;
		saved.access_token = null;
		saved.refresh_token = null;
		saved.account_id = null;
		saved.username = null;
		saved.is_anonymous = true;
		saved.server_cleared_level = -1;
		saved.pending_segments.Clear();
		CurrentPlayer = null;
		Save();
		NotifyAccountChanged();
		callback?.Invoke(null);
	}

	// ---- GorillaEye run transport ----------------------------------------------

	public void StartRun(int level, Action<RunChallenge, string> callback)
	{
		Enqueue(StartRunJob(level, callback), failure => callback(null, failure));
	}

	private IEnumerator StartRunJob(int level, Action<RunChallenge, string> callback)
	{
		yield return EnsureAccountJob();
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
			}
		}
		callback(error == null ? challenge : null, error);
	}

	// QueueSegment persists the trace before sending, so a lost reply or a closed
	// tab does not discard play the server has not yet seen.
	public void QueueSegment(string runId, int index, string inputs, string clientState, bool final)
	{
		if (string.IsNullOrEmpty(runId) || string.IsNullOrEmpty(inputs)) return;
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
			final = final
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
				",\"final\":" + (segment.final ? "true" : "false") + "}";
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
				yield return RefreshProgress();
				if (error != null) break;
			}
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
		if (GorillaEyeRecorder.Instance != null) GorillaEyeRecorder.Instance.OnRejected(reason);
	}
}
