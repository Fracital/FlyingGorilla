using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public sealed partial class RankedApi
{
	[Serializable] private sealed class SocketProblem { public string code; public string message; public int status; }
	[Serializable] private sealed class SocketRunPresence { public bool active; public bool owner; }
	[Serializable] private sealed class SocketEnvelope { public int v; public string id; public string @event; public bool ok; public SocketProblem error; public SocketRunPresence body; }

	private string socketUrl;
	private int socketState;
	private string socketFailure;
	private readonly Queue<string> socketInbox = new Queue<string>();
	private readonly object socketInboxLock = new object();
	private ClientWebSocket nativeSocket;
	private int socketCommandID;
	private bool socketDestroyed;
	private bool socketResyncQueued;
	private float socketRetryAt;
	private float socketRetryDelay = 1f;

#if UNITY_WEBGL && !UNITY_EDITOR
	[DllImport("__Internal")] private static extern int FgSocketConnect(string objectName, string url);
	[DllImport("__Internal")] private static extern int FgSocketSend(string message);
	[DllImport("__Internal")] private static extern void FgSocketClose();
#endif

	private static string DeriveSocketUrl(string apiUrl)
	{
		Uri uri;
		if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out uri)) return "wss://pages.eli.gift/fg/socket";
		string scheme = uri.Scheme == "http" ? "ws" : "wss";
		return scheme + "://" + uri.Authority + "/fg/socket";
	}

	public void OnFgSocketOpen(string ignored)
	{
		socketFailure = null;
		socketState = 2;
		socketRetryDelay = 1f;
	}

	public void OnFgSocketMessage(string message)
	{
		if (string.IsNullOrEmpty(message) || HandleSocketEvent(message)) return;
		EnqueueSocketMessage(message);
	}

	private void EnqueueSocketMessage(string message)
	{
		lock (socketInboxLock) socketInbox.Enqueue(message);
	}

	private bool TryDequeueSocketMessage(out string message)
	{
		lock (socketInboxLock)
		{
			if (socketInbox.Count > 0) { message = socketInbox.Dequeue(); return true; }
		}
		message = null;
		return false;
	}

	private bool HasSocketMessages()
	{
		lock (socketInboxLock) return socketInbox.Count > 0;
	}

	private void ClearSocketMessages()
	{
		lock (socketInboxLock) socketInbox.Clear();
	}

	private bool HandleSocketEvent(string message)
	{
		SocketEnvelope envelope = null;
		try { envelope = JsonUtility.FromJson<SocketEnvelope>(message); } catch (Exception) { }
		if (envelope == null || envelope.v != 1 || envelope.@event != "run.presence" || envelope.body == null) return false;
		RunActive = envelope.body.active && !envelope.body.owner;
		NotifyAccountChanged();
		return true;
	}

	public static bool IsSocketResponseFor(string message, string id)
	{
		SocketEnvelope envelope = null;
		try { envelope = JsonUtility.FromJson<SocketEnvelope>(message); } catch (Exception) { }
		return envelope != null && envelope.v == 1 && string.IsNullOrEmpty(envelope.@event) && envelope.id == id;
	}

	public void OnFgSocketClosed(string reason)
	{
		socketFailure = string.IsNullOrEmpty(reason) ? "WebSocket closed" : reason;
		socketState = 0;
		socketRetryAt = Time.realtimeSinceStartup + socketRetryDelay;
	}

	private void Update()
	{
		if (socketDestroyed || socketState != 0 || socketResyncQueued || !HasSession
			|| Time.realtimeSinceStartup < socketRetryAt) return;
		socketResyncQueued = true;
		Enqueue(RecoverSocket(), null);
	}

	private IEnumerator RecoverSocket()
	{
		yield return EnsureSocket();
		if (socketState == 2)
		{
			// Presence is only pushed on run start/end, so a client that was offline
			// for that event must pull state.get once to re-learn active_run.
			yield return RefreshAccountStateJob(null);
		}
		if (socketState == 2 && error == null)
		{
			socketRetryDelay = 1f;
			socketRetryAt = 0f;
		}
		else
		{
			socketRetryDelay = Mathf.Min(socketRetryDelay * 2f, 30f);
			socketRetryAt = Time.realtimeSinceStartup + socketRetryDelay;
		}
		socketResyncQueued = false;
	}

	private void OnDestroy()
	{
		socketDestroyed = true;
#if UNITY_WEBGL && !UNITY_EDITOR
		FgSocketClose();
#else
		try { nativeSocket?.Dispose(); } catch (Exception) { }
		nativeSocket = null;
#endif
		socketState = 0;
	}

	private IEnumerator EnsureSocket()
	{
		if (socketState == 2) yield break;
		socketFailure = null;
		ClearSocketMessages();
		socketState = 1;
#if UNITY_WEBGL && !UNITY_EDITOR
		if (FgSocketConnect(gameObject.name, socketUrl) == 0)
		{
			socketState = 0;
			socketFailure = "Cannot connect to ranked service";
			yield break;
		}
		float deadline = Time.realtimeSinceStartup + 15f;
		while (socketState == 1 && Time.realtimeSinceStartup < deadline) yield return null;
		if (socketState != 2)
		{
			FgSocketClose();
			socketState = 0;
			if (string.IsNullOrEmpty(socketFailure)) socketFailure = "Cannot connect to ranked service";
		}
#else
		try { nativeSocket?.Dispose(); } catch (Exception) { }
		nativeSocket = new ClientWebSocket();
		nativeSocket.Options.AddSubProtocol("fg.v1");
		Task connect = nativeSocket.ConnectAsync(new Uri(socketUrl), CancellationToken.None);
		float deadline = Time.realtimeSinceStartup + 15f;
		while (!connect.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
		if (!connect.IsCompleted || connect.IsFaulted || nativeSocket.State != WebSocketState.Open)
		{
			socketFailure = "Cannot connect to ranked service";
			socketState = 0;
			try { nativeSocket.Dispose(); } catch (Exception) { }
			nativeSocket = null;
		}
		else socketState = 2;
#endif
	}

	private IEnumerator SocketRequest(string method, string path, object body, string bearer, Action<string> raw)
	{
		error = null;
		response = null;
		status = 0;
		string operation;
		string bodyJson;
		if (!SocketCommand(method, path, body, out operation, out bodyJson))
		{
			error = "This service capability is not available over the game socket";
			status = 501;
			yield break;
		}

		string id = (++socketCommandID).ToString("x") + "_" + Guid.NewGuid().ToString("N").Substring(0, 12);
		string command = "{\"v\":1,\"id\":\"" + id + "\",\"op\":\"" + operation + "\",\"body\":" + bodyJson;
		if (!string.IsNullOrEmpty(bearer)) command += ",\"auth\":\"" + JsonEscape(bearer) + "\"";
		command += "}";
		bool replaySafe = method == "GET" || bodyJson.Contains("\"idempotency_key\"") || operation == "run.segment";

		for (int attempt = 0; attempt < (replaySafe ? 2 : 1); attempt++)
		{
			yield return EnsureSocket();
			if (socketState != 2) continue;
			socketFailure = null;
			string replyText = null;
#if UNITY_WEBGL && !UNITY_EDITOR
			if (FgSocketSend(command) == 0)
			{
				socketState = 0;
				socketFailure = "Cannot send ranked command";
				continue;
			}
			float deadline = Time.realtimeSinceStartup + 15f;
			while (!HasSocketMessages() && socketState == 2 && Time.realtimeSinceStartup < deadline) yield return null;
			string candidate;
			while (TryDequeueSocketMessage(out candidate))
			{
				if (HandleSocketEvent(candidate)) continue;
				if (IsSocketResponseFor(candidate, id)) { replyText = candidate; break; }
			}
#else
			Task<string> roundTrip = NativeRoundTrip(command, id);
			float deadline = Time.realtimeSinceStartup + 15f;
			while (!roundTrip.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
			string pendingEvent;
			while (TryDequeueSocketMessage(out pendingEvent)) HandleSocketEvent(pendingEvent);
			if (roundTrip.IsCompleted && !roundTrip.IsFaulted) replyText = roundTrip.Result;
#endif
			if (string.IsNullOrEmpty(replyText))
			{
				socketState = 0;
				socketFailure = "Ranked command timed out";
				continue;
			}

			SocketEnvelope envelope = null;
			try { envelope = JsonUtility.FromJson<SocketEnvelope>(replyText); } catch (Exception) { }
			if (envelope == null || envelope.v != 1 || envelope.id != id)
			{
				error = "Invalid ranked service response";
				yield break;
			}
			if (!envelope.ok)
			{
				status = envelope.error?.status ?? 0;
				error = envelope.error?.message ?? "Ranked service unavailable";
				string problem = "{\"error\":{\"code\":\"" + JsonEscape(envelope.error?.code ?? "unavailable") + "\",\"message\":\"" + JsonEscape(error) + "\"}}";
				response = ParseResponse(problem);
				raw?.Invoke(problem);
				yield break;
			}
			status = 200;
			string payload = ExtractTopLevelValue(replyText, "body") ?? "{}";
			raw?.Invoke(payload);
			yield break;
		}
		error = replaySafe ? (socketFailure ?? "Cannot connect to ranked service") : "Connection lost; outcome unknown, retry from saved state";
	}

#if !UNITY_WEBGL || UNITY_EDITOR
	private async Task<string> NativeRoundTrip(string command, string id)
	{
		byte[] outgoing = Encoding.UTF8.GetBytes(command);
		await nativeSocket.SendAsync(new ArraySegment<byte>(outgoing), WebSocketMessageType.Text, true, CancellationToken.None);
		// The server pushes run.presence events on the same socket, so a reply is
		// not necessarily the next frame.
		while (true)
		{
			byte[] incoming = new byte[65536];
			int length = 0;
			WebSocketReceiveResult result;
			do
			{
				result = await nativeSocket.ReceiveAsync(new ArraySegment<byte>(incoming, length, incoming.Length - length), CancellationToken.None);
				if (result.MessageType == WebSocketMessageType.Close) throw new WebSocketException("Socket closed");
				length += result.Count;
				if (length == incoming.Length && !result.EndOfMessage) throw new WebSocketException("Socket reply too large");
			} while (!result.EndOfMessage);
			string text = Encoding.UTF8.GetString(incoming, 0, length);

			SocketEnvelope envelope = null;
			try { envelope = JsonUtility.FromJson<SocketEnvelope>(text); } catch (Exception) { }
			if (envelope == null) continue;
			if (!string.IsNullOrEmpty(envelope.@event))
			{
				// Applied by the caller; Unity APIs are not safe off the main thread.
				EnqueueSocketMessage(text);
				continue;
			}
			if (IsSocketResponseFor(text, id)) return text;
		}
	}
#endif

	private static bool SocketCommand(string method, string path, object body, out string operation, out string bodyJson)
	{
		operation = null;
		string cleanPath = path;
		string query = null;
		int queryIndex = path.IndexOf('?');
		if (queryIndex >= 0) { cleanPath = path.Substring(0, queryIndex); query = path.Substring(queryIndex + 1); }
		var routes = new Dictionary<string, string>
		{
			{"GET /config", "config.get"}, {"POST /accounts/anonymous", "auth.anonymous"}, {"POST /auth/login", "auth.login"},
			{"POST /auth/refresh", "auth.refresh"}, {"POST /auth/logout", "auth.logout"}, {"POST /auth/logout-all", "auth.logout_all"},
			{"GET /account", "account.get"}, {"PATCH /account", "account.update"}, {"DELETE /account", "account.delete"},
			{"PATCH /account/username", "account.username"}, {"POST /account/claim", "account.claim"}, {"POST /account/password", "account.password"},
			{"POST /account/link-device", "account.link_device"}, {"GET /account/sessions", "account.sessions"}, {"GET /me", "state.get"},
			{"GET /wallet", "wallet.get"}, {"POST /wallet/consume", "wallet.consume"}, {"GET /inventory", "inventory.get"},
			{"POST /inventory/consume", "inventory.consume"}, {"POST /inventory/open", "inventory.open"}, {"GET /skins", "skins.get"},
			{"POST /skins/select", "skins.select"}, {"POST /skins/claim", "skins.claim"}, {"POST /skins/upgrade", "skins.upgrade"},
			{"POST /gatcha/draw", "gatcha.draw"}, {"POST /slot/spin", "slot.spin"}, {"GET /leaderboard", "leaderboard.get"},
			{"GET /leaderboard/me", "leaderboard.self"}, {"POST /stats/endless", "stats.endless"}, {"POST /stats/slot", "stats.slot"},
			{"POST /runs/start", "run.start"}, {"POST /runs/bananas", "run.bananas"}
		};
		if (cleanPath.StartsWith("/account/sessions/", StringComparison.Ordinal) && method == "DELETE")
		{
			operation = "account.session.revoke";
			bodyJson = AddJsonString(body, "session_id", Uri.UnescapeDataString(cleanPath.Substring(18)));
			return true;
		}
		if (cleanPath.StartsWith("/runs/", StringComparison.Ordinal) && cleanPath.EndsWith("/segments", StringComparison.Ordinal) && method == "POST")
		{
			operation = "run.segment";
			bodyJson = AddJsonString(body, "run_id", cleanPath.Substring(6, cleanPath.Length - 15));
			return true;
		}
		if (!routes.TryGetValue(method + " " + cleanPath, out operation)) { bodyJson = "{}"; return false; }
		bodyJson = query != null ? QueryJson(query) : BodyJson(body);
		return true;
	}

	private static string BodyJson(object body)
	{
		if (body == null) return "{}";
		string text = body as string;
		return text ?? JsonUtility.ToJson(body);
	}

	private static string AddJsonString(object body, string name, string value)
	{
		string json = BodyJson(body).Trim();
		if (json.Length < 2 || json[0] != '{' || json[json.Length - 1] != '}') json = "{}";
		string prefix = json.Length == 2 ? "{" : json.Substring(0, json.Length - 1) + ",";
		return prefix + "\"" + name + "\":\"" + JsonEscape(value) + "\"}";
	}

	private static string QueryJson(string query)
	{
		var result = new StringBuilder("{");
		string[] pairs = query.Split('&');
		bool first = true;
		foreach (string pair in pairs)
		{
			if (pair.Length == 0) continue;
			int split = pair.IndexOf('=');
			string key = Uri.UnescapeDataString((split < 0 ? pair : pair.Substring(0, split)).Replace('+', ' '));
			string value = Uri.UnescapeDataString((split < 0 ? "" : pair.Substring(split + 1)).Replace('+', ' '));
			if (!first) result.Append(',');
			first = false;
			result.Append('"').Append(JsonEscape(key)).Append("\":\"").Append(JsonEscape(value)).Append('"');
		}
		return result.Append('}').ToString();
	}

	private static string JsonEscape(string value)
	{
		if (value == null) return "";
		return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
	}

	private static string ExtractTopLevelValue(string json, string property)
	{
		string marker = "\"" + property + "\"";
		int index = json.IndexOf(marker, StringComparison.Ordinal);
		if (index < 0) return null;
		index = json.IndexOf(':', index + marker.Length);
		if (index < 0) return null;
		index++;
		while (index < json.Length && char.IsWhiteSpace(json[index])) index++;
		int start = index;
		if (index >= json.Length) return null;
		if (json[index] == '{' || json[index] == '[')
		{
			char open = json[index], close = open == '{' ? '}' : ']';
			int depth = 0; bool quoted = false, escaped = false;
			for (; index < json.Length; index++)
			{
				char current = json[index];
				if (quoted) { if (escaped) escaped = false; else if (current == '\\') escaped = true; else if (current == '"') quoted = false; continue; }
				if (current == '"') quoted = true;
				else if (current == open) depth++;
				else if (current == close && --depth == 0) return json.Substring(start, index - start + 1);
			}
		}
		int end = json.IndexOfAny(new[] { ',', '}' }, start);
		return end < 0 ? null : json.Substring(start, end - start).Trim();
	}
}