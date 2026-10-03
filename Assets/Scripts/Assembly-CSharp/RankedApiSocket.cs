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
	private static readonly Dictionary<string, string> SocketRoutes = new Dictionary<string, string>
	{
		{"GET /config", "config.get"}, {"POST /accounts/anonymous", "auth.anonymous"}, {"POST /auth/login", "auth.login"},
		{"POST /auth/passkey", "auth.passkey"},
		{"POST /auth/passkey/begin", "auth.passkey.begin"},
		{"POST /auth/refresh", "auth.refresh"}, {"POST /auth/logout", "auth.logout"}, {"POST /auth/logout-all", "auth.logout_all"},
		{"GET /account", "account.get"}, {"PATCH /account", "account.update"}, {"DELETE /account", "account.delete"},
		{"PATCH /account/username", "account.username"}, {"POST /account/claim", "account.claim"}, {"POST /account/password", "account.password"},
		{"POST /account/passkeys/begin", "account.passkey.begin"}, {"POST /account/passkeys/finish", "account.passkey.finish"},
		{"GET /account/passkeys", "account.passkeys"},
		{"POST /account/link-device", "account.link_device"}, {"GET /account/sessions", "account.sessions"}, {"GET /me", "state.get"},
		{"GET /wallet", "wallet.get"}, {"POST /wallet/consume", "wallet.consume"}, {"GET /inventory", "inventory.get"},
		{"POST /inventory/consume", "inventory.consume"}, {"POST /inventory/open", "inventory.open"}, {"GET /skins", "skins.get"},
		{"POST /skins/select", "skins.select"}, {"POST /skins/claim", "skins.claim"}, {"POST /skins/upgrade", "skins.upgrade"},
		{"POST /gatcha/draw", "gatcha.draw"}, {"POST /slot/spin", "slot.spin"}, {"POST /slot/chest", "slot.chest"}, {"GET /leaderboard", "leaderboard.get"},
		{"GET /leaderboard/me", "leaderboard.self"}, {"POST /stats/endless", "stats.endless"}, {"POST /stats/slot", "stats.slot"},
		{"POST /runs/start", "run.start"}, {"POST /runs/bananas", "run.bananas"}
	};

	private string socketUrl;
	private int socketState;
	private string socketFailure;
	private readonly Queue<string> socketInbox = new Queue<string>();
	private readonly object socketInboxLock = new object();
	private readonly byte[] socketReceiveBuffer = new byte[65536];
	private ClientWebSocket nativeSocket;
	private int socketCommandID;
	private string socketBoundBearer;
	private bool socketBinary;
	private bool socketDestroyed;
	private bool socketResyncQueued;
	private bool socketStateRefreshQueued;
	private float socketRetryAt;
	private float socketRetryDelay = 1f;

#if UNITY_WEBGL && !UNITY_EDITOR
	[DllImport("__Internal")] private static extern int FgSocketConnect(string objectName, string url);
	[DllImport("__Internal")] private static extern int FgSocketSend(string message);
	[DllImport("__Internal")] private static extern int FgSocketSendBinary(byte[] message, int messageLength);
	[DllImport("__Internal")] private static extern int FgSocketReceiveBinary(byte[] target, int targetCapacity);
	[DllImport("__Internal")] private static extern int FgSocketIsOpen();
	[DllImport("__Internal")] private static extern void FgSocketClose();
#endif

	private static string DeriveSocketUrl(string apiUrl)
	{
		Uri uri;
		if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out uri)) return "wss://pages.eli.gift/fg/socket";
		string scheme = uri.Scheme == "http" ? "ws" : "wss";
		string path = uri.AbsolutePath.TrimEnd('/');
		if (path.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase))
			path = path.Substring(0, path.Length - "/index.html".Length);
		return scheme + "://" + uri.Authority + path + "/socket";
	}

	public void OnFgSocketOpen(string protocol)
	{
		socketFailure = null;
		socketBinary = protocol == "fg.v2";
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
		if (envelope == null || envelope.v != 1 || string.IsNullOrEmpty(envelope.@event)) return false;
		return HandleSocketEventEnvelope(envelope);
	}

	private bool HandleSocketEventEnvelope(SocketEnvelope envelope)
	{
		if (envelope.@event == "state.changed")
		{
			QueueSocketStateRefresh();
			return true;
		}
		if (envelope.@event != "run.presence" || envelope.body == null) return false;
		RunActive = envelope.body.active && !envelope.body.owner;
		NotifyAccountChanged();
		return true;
	}

	private void QueueSocketStateRefresh()
	{
		if (socketStateRefreshQueued || socketDestroyed || !HasSession) return;
		socketStateRefreshQueued = true;
		Enqueue(RefreshSocketStateChangedJob());
	}

	private IEnumerator RefreshSocketStateChangedJob()
	{
		yield return RefreshAccountStateJob(null);
		socketStateRefreshQueued = false;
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
		socketBoundBearer = null;
		socketBinary = false;
		socketState = 0;
		socketRetryAt = Time.realtimeSinceStartup + socketRetryDelay;
	}

	private void Update()
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		if (socketState == 2 && FgSocketIsOpen() == 0)
		{
			OnFgSocketClosed("WebSocket connection lost");
		}
		PumpSocketEvents();
#else
		if (socketState == 2 && (nativeSocket == null || nativeSocket.State != WebSocketState.Open))
		{
			OnFgSocketClosed("WebSocket connection lost");
		}
#endif
		if (socketDestroyed || socketState != 0 || socketResyncQueued || !HasSession
			|| Time.realtimeSinceStartup < socketRetryAt) return;
		socketResyncQueued = true;
		Enqueue(RecoverSocket(), null);
	}

#if UNITY_WEBGL && !UNITY_EDITOR
	private void PumpSocketEvents()
	{
		if (socketState != 2 || !socketBinary || draining) return;
		for (int index = 0; index < 8; index++)
		{
			int length = FgSocketReceiveBinary(socketReceiveBuffer, socketReceiveBuffer.Length);
			if (length == 0) return;
			if (length < 0)
			{
				OnFgSocketClosed("Ranked event too large");
				return;
			}
			if (!TryDecodeSocketBinaryFrame(socketReceiveBuffer, length, out uint sequence, out byte kind, out string payload)
				|| sequence != 0 || kind != 3)
			{
				OnFgSocketClosed("Invalid ranked event");
				return;
			}
			HandleSocketBinaryEvent(payload);
		}
	}
#endif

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
		socketBoundBearer = null;
		socketBinary = false;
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
		nativeSocket.Options.AddSubProtocol("fg.v2");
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
		else
		{
			socketBinary = nativeSocket.SubProtocol == "fg.v2";
			socketState = 2;
		}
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

		uint sequence = unchecked((uint)++socketCommandID);
		if (sequence == 0) sequence = unchecked((uint)++socketCommandID);
		bool replaySafe = method == "GET" || bodyJson.Contains("\"idempotency_key\"") || operation == "run.segment";

		for (int attempt = 0; attempt < (replaySafe ? 2 : 1); attempt++)
		{
			yield return EnsureSocket();
			if (socketState != 2) continue;
			string commandBearer = socketBinary && bearer == socketBoundBearer ? null : bearer;
			byte[] binaryCommand = socketBinary ? BuildSocketBinaryCommand(sequence, operation, bodyJson, commandBearer) : null;
			string textCommand = socketBinary ? null : BuildSocketTextCommand(sequence, operation, bodyJson, commandBearer);
			socketFailure = null;
			string replyText = null;
#if UNITY_WEBGL && !UNITY_EDITOR
			int sent = socketBinary ? FgSocketSendBinary(binaryCommand, binaryCommand.Length) : FgSocketSend(textCommand);
			if (sent == 0)
			{
				socketState = 0;
				socketFailure = "Cannot send ranked command";
				continue;
			}
			float deadline = Time.realtimeSinceStartup + 15f;
			while (socketState == 2 && Time.realtimeSinceStartup < deadline)
			{
				if (!socketBinary)
				{
					string candidate;
					if (!TryDequeueSocketMessage(out candidate))
					{
						yield return null;
						continue;
					}
					if (HandleSocketEvent(candidate)) continue;
					if (IsSocketResponseFor(candidate, sequence.ToString(System.Globalization.CultureInfo.InvariantCulture)))
					{
						replyText = candidate;
						break;
					}
					continue;
				}
				int length = FgSocketReceiveBinary(socketReceiveBuffer, socketReceiveBuffer.Length);
				if (length < 0)
				{
					socketFailure = "Ranked reply too large";
					break;
				}
				if (length == 0)
				{
					yield return null;
					continue;
				}
				if (!TryDecodeSocketBinaryFrame(socketReceiveBuffer, length, out uint receivedSequence, out byte kind, out string responsePayload))
				{
					socketFailure = "Invalid ranked service response";
					break;
				}
				if (kind == 3)
				{
					HandleSocketBinaryEvent(responsePayload);
					continue;
				}
				if (kind == 2 && receivedSequence == sequence) { replyText = responsePayload; break; }
			}
#else
			Task<string> roundTrip = NativeRoundTrip(binaryCommand, textCommand, sequence, socketBinary);
			float deadline = Time.realtimeSinceStartup + 15f;
			while (!roundTrip.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
			string pendingEvent;
			while (TryDequeueSocketMessage(out pendingEvent))
			{
				if (socketBinary) HandleSocketBinaryEvent(pendingEvent);
				else HandleSocketEvent(pendingEvent);
			}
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
			if (envelope == null)
			{
				error = "Invalid ranked service response";
				yield break;
			}
			if (socketBinary && !string.IsNullOrEmpty(commandBearer) && (envelope.ok || envelope.error?.code != "unauthorized"))
			{
				socketBoundBearer = commandBearer;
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
	private async Task<string> NativeRoundTrip(byte[] binaryCommand, string textCommand, uint sequence, bool binaryProtocol)
	{
		byte[] outgoing = binaryProtocol ? binaryCommand : Encoding.UTF8.GetBytes(textCommand);
		WebSocketMessageType outgoingType = binaryProtocol ? WebSocketMessageType.Binary : WebSocketMessageType.Text;
		await nativeSocket.SendAsync(new ArraySegment<byte>(outgoing), outgoingType, true, CancellationToken.None);
		// The server pushes run.presence events on the same socket, so a reply is
		// not necessarily the next frame.
		while (true)
		{
			int length = 0;
			WebSocketReceiveResult result;
			do
			{
				result = await nativeSocket.ReceiveAsync(new ArraySegment<byte>(socketReceiveBuffer, length, socketReceiveBuffer.Length - length), CancellationToken.None);
				if (result.MessageType == WebSocketMessageType.Close) throw new WebSocketException("Socket closed");
				length += result.Count;
				if (length == socketReceiveBuffer.Length && !result.EndOfMessage) throw new WebSocketException("Socket reply too large");
			} while (!result.EndOfMessage);
			if (!binaryProtocol)
			{
				if (result.MessageType != WebSocketMessageType.Text) throw new WebSocketException("Invalid text socket reply");
				string text = Encoding.UTF8.GetString(socketReceiveBuffer, 0, length);
				SocketEnvelope envelope = null;
				try { envelope = JsonUtility.FromJson<SocketEnvelope>(text); } catch (Exception) { }
				if (envelope == null) continue;
				if (!string.IsNullOrEmpty(envelope.@event))
				{
					EnqueueSocketMessage(text);
					continue;
				}
				if (IsSocketResponseFor(text, sequence.ToString(System.Globalization.CultureInfo.InvariantCulture))) return text;
				continue;
			}
			if (result.MessageType != WebSocketMessageType.Binary ||
				!TryDecodeSocketBinaryFrame(socketReceiveBuffer, length, out uint receivedSequence, out byte kind, out string payload))
			{
				throw new WebSocketException("Invalid binary socket reply");
			}
			if (kind == 3)
			{
				// Applied by the caller; Unity APIs are not safe off the main thread.
				EnqueueSocketMessage(payload);
				continue;
			}
			if (kind == 2 && receivedSequence == sequence) return payload;
		}
	}
#endif

	private static string BuildSocketTextCommand(uint sequence, string operation, string bodyJson, string bearer)
	{
		string command = "{\"v\":1,\"id\":\"" + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) +
			"\",\"op\":\"" + JsonEscape(operation) + "\",\"body\":" + bodyJson;
		if (!string.IsNullOrEmpty(bearer)) command += ",\"auth\":\"" + JsonEscape(bearer) + "\"";
		return command + "}";
	}

	private static byte[] BuildSocketBinaryCommand(uint sequence, string operation, string bodyJson, string bearer)
	{
		string payload = "{\"op\":\"" + JsonEscape(operation) + "\",\"body\":" + bodyJson;
		if (!string.IsNullOrEmpty(bearer)) payload += ",\"auth\":\"" + JsonEscape(bearer) + "\"";
		payload += "}";
		byte[] body = Encoding.UTF8.GetBytes(payload);
		byte[] frame = new byte[14 + body.Length];
		frame[0] = (byte)'F';
		frame[1] = (byte)'G';
		frame[2] = 2;
		frame[3] = 1;
		WriteSocketUInt32(frame, 6, sequence);
		WriteSocketUInt32(frame, 10, (uint)body.Length);
		System.Buffer.BlockCopy(body, 0, frame, 14, body.Length);
		return frame;
	}

	private static bool TryDecodeSocketBinaryFrame(byte[] frame, int length, out uint sequence, out byte kind, out string payload)
	{
		sequence = 0;
		kind = 0;
		payload = null;
		if (frame == null || length < 14 || length > frame.Length || frame[0] != (byte)'F' || frame[1] != (byte)'G' ||
			frame[2] != 2 || frame[4] != 0 || frame[5] != 0) return false;
		sequence = ReadSocketUInt32(frame, 6);
		kind = frame[3];
		if ((kind == 2 && sequence == 0) || (kind == 3 && sequence != 0) || (kind != 2 && kind != 3)) return false;
		uint payloadLength = ReadSocketUInt32(frame, 10);
		if (payloadLength != (uint)(length - 14)) return false;
		payload = Encoding.UTF8.GetString(frame, 14, (int)payloadLength);
		return true;
	}

	private void HandleSocketBinaryEvent(string payload)
	{
		SocketEnvelope envelope = null;
		try { envelope = JsonUtility.FromJson<SocketEnvelope>(payload); } catch (Exception) { }
		if (envelope != null && !string.IsNullOrEmpty(envelope.@event)) HandleSocketEventEnvelope(envelope);
	}

	private static void WriteSocketUInt32(byte[] target, int offset, uint value)
	{
		target[offset] = (byte)(value >> 24);
		target[offset + 1] = (byte)(value >> 16);
		target[offset + 2] = (byte)(value >> 8);
		target[offset + 3] = (byte)value;
	}

	private static uint ReadSocketUInt32(byte[] source, int offset)
	{
		return ((uint)source[offset] << 24) | ((uint)source[offset + 1] << 16) |
			((uint)source[offset + 2] << 8) | source[offset + 3];
	}

	private static bool SocketCommand(string method, string path, object body, out string operation, out string bodyJson)
	{
		operation = null;
		string cleanPath = path;
		string query = null;
		int queryIndex = path.IndexOf('?');
		if (queryIndex >= 0) { cleanPath = path.Substring(0, queryIndex); query = path.Substring(queryIndex + 1); }
		if (cleanPath.StartsWith("/account/sessions/", StringComparison.Ordinal) && method == "DELETE")
		{
			operation = "account.session.revoke";
			bodyJson = AddJsonString(body, "session_id", Uri.UnescapeDataString(cleanPath.Substring(18)));
			return true;
		}
		if (cleanPath.StartsWith("/account/passkeys/", StringComparison.Ordinal) && (method == "PATCH" || method == "DELETE"))
		{
			operation = method == "PATCH" ? "account.passkey.rename" : "account.passkey.delete";
			bodyJson = AddJsonString(body, "credential_id", Uri.UnescapeDataString(cleanPath.Substring(18)));
			return true;
		}
		if (cleanPath.StartsWith("/runs/", StringComparison.Ordinal) && cleanPath.EndsWith("/segments", StringComparison.Ordinal) && method == "POST")
		{
			operation = "run.segment";
			bodyJson = AddJsonString(body, "run_id", cleanPath.Substring(6, cleanPath.Length - 15));
			return true;
		}
		if (!SocketRoutes.TryGetValue(method + " " + cleanPath, out operation)) { bodyJson = "{}"; return false; }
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