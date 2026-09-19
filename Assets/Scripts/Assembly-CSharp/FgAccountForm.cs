using System;
using System.Runtime.InteropServices;
using UnityEngine;

// Bridges the account form to real DOM inputs on WebGL. Password managers cannot
// see Unity's canvas, so in-canvas fields get no autofill or save prompt.
public class FgAccountForm : MonoBehaviour
{
	public const string HostObjectName = "FgAccountForm";

	public enum Mode
	{
		SignIn = 0,
		Create = 1
	}

	[Serializable]
	private struct Submission
	{
		public int mode;
		public int intent;
		public string username;
		public string password;
		public string display_name;
		public string new_username;
		public string current_password;
		public string new_password;
		public string session_id;
		public bool session_current;
		public string credential_id;
		public string passkey_name;
	}

	[Serializable]
	private sealed class SessionList
	{
		public RankedApi.AccountSession[] sessions;
	}

	[Serializable]
	private sealed class PasskeyList
	{
		public RankedApi.AccountPasskey[] passkeys;
	}

#if UNITY_WEBGL && !UNITY_EDITOR
	[DllImport("__Internal")]
	private static extern int FgAccountFormSupported();

	[DllImport("__Internal")]
	private static extern int FgPasskeySupported();

	[DllImport("__Internal")]
	private static extern void FgAccountFormOpen(string objectName, int mode, string username, string accountJson);

	[DllImport("__Internal")]
	private static extern void FgAccountFormFail(string message);

	[DllImport("__Internal")]
	private static extern void FgAccountFormUpdate(string accountJson, string sessionsJson, string passkeysJson, string message);

	[DllImport("__Internal")]
	private static extern void FgAccountFormClose();

	[DllImport("__Internal")]
	private static extern void FgPasskeyGet(string objectName, string challengeJson);

	[DllImport("__Internal")]
	private static extern void FgPasskeyCreate(string objectName, string challengeJson);
#endif

	private static FgAccountForm _instance;
	private static Action<Mode, string, string> _onSubmit;
	private static Action _onCancel;
	private static Action<string, string> _onPasskey;
	private static bool _managedRefreshInFlight;
	private static bool _managedRefreshQueued;
	private static int _openGeneration;

	// False on non-WebGL players, where callers must fall back to in-canvas fields.
	public static bool Supported
	{
		get
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return FgAccountFormSupported() != 0;
#else
			return false;
#endif
		}
	}

	public static bool IsOpen { get; private set; }

	public static bool PasskeysSupported
	{
		get
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return FgPasskeySupported() != 0;
#else
			return false;
#endif
		}
	}

	private static FgAccountForm Host()
	{
		if (_instance == null)
		{
			GameObject host = GameObject.Find(HostObjectName);
			if (host == null)
			{
				host = new GameObject(HostObjectName);
				DontDestroyOnLoad(host);
			}
			_instance = host.GetComponent<FgAccountForm>() ?? host.AddComponent<FgAccountForm>();
		}
		return _instance;
	}

	// onSubmit receives the raw credential; the server remains authoritative on validation.
	public static bool Open(Mode mode, string presetUsername, Action<Mode, string, string> onSubmit, Action onCancel)
	{
		if (!Supported)
		{
			return false;
		}
		Host();
		_onSubmit = onSubmit;
		_onCancel = onCancel;
		IsOpen = true;
		_openGeneration++;
		RankedApi.AccountChanged -= HandleAccountChanged;
		RankedApi.AccountChanged += HandleAccountChanged;
#if UNITY_WEBGL && !UNITY_EDITOR
		WebGLInput.captureAllKeyboardInput = false;
		FgAccountFormOpen(HostObjectName, (int)mode, presetUsername ?? string.Empty,
			JsonUtility.ToJson(RankedApi.Instance.GetAccountHubSnapshot()));
#endif
		return true;
	}

	// Keeps the form open so a filled-in credential survives a rejected attempt.
	public static void Fail(string message)
	{
		if (!IsOpen)
		{
			return;
		}
#if UNITY_WEBGL && !UNITY_EDITOR
		FgAccountFormFail(message ?? string.Empty);
#endif
	}

	public static void Refresh(string message = null, RankedApi.AccountSession[] sessions = null, RankedApi.AccountPasskey[] passkeys = null)
	{
		if (!IsOpen)
		{
			return;
		}
#if UNITY_WEBGL && !UNITY_EDITOR
		string sessionJson = sessions == null ? string.Empty : JsonUtility.ToJson(new SessionList { sessions = sessions });
		string passkeyJson = passkeys == null ? string.Empty : JsonUtility.ToJson(new PasskeyList { passkeys = passkeys });
		FgAccountFormUpdate(JsonUtility.ToJson(RankedApi.Instance.GetAccountHubSnapshot()), sessionJson, passkeyJson, message ?? string.Empty);
#endif
	}

	public static void Close()
	{
		if (!IsOpen)
		{
			return;
		}
		IsOpen = false;
		_openGeneration++;
		_managedRefreshInFlight = false;
		_managedRefreshQueued = false;
		RankedApi.AccountChanged -= HandleAccountChanged;
		_onSubmit = null;
		_onCancel = null;
#if UNITY_WEBGL && !UNITY_EDITOR
		FgAccountFormClose();
		WebGLInput.captureAllKeyboardInput = true;
#endif
	}

	private static void HandleAccountChanged()
	{
		if (!IsOpen || !RankedApi.Instance.GetAccountHubSnapshot().is_secured)
		{
			return;
		}
		if (_managedRefreshInFlight)
		{
			_managedRefreshQueued = true;
			return;
		}
		RefreshManagedData(_openGeneration);
	}

	private static void RefreshManagedData(int generation)
	{
		_managedRefreshInFlight = true;
		RankedApi.Instance.ListAccountSessions((sessions, sessionFailure) =>
		{
			if (!IsOpen || generation != _openGeneration)
			{
				_managedRefreshInFlight = false;
				return;
			}
			RankedApi.Instance.ListAccountPasskeys((passkeys, passkeyFailure) =>
			{
				if (IsOpen && generation == _openGeneration && sessionFailure == null && passkeyFailure == null)
				{
					Refresh(null, sessions, passkeys);
				}
				_managedRefreshInFlight = false;
				if (_managedRefreshQueued && IsOpen && generation == _openGeneration)
				{
					_managedRefreshQueued = false;
					RefreshManagedData(generation);
				}
			});
		});
	}

	public static void PerformPasskey(string challengeJson, bool create, Action<string, string> callback)
	{
		if (!PasskeysSupported)
		{
			callback?.Invoke(null, "Passkeys require a supported browser");
			return;
		}
		Host();
		_onPasskey = callback;
#if UNITY_WEBGL && !UNITY_EDITOR
		if (create) FgPasskeyCreate(HostObjectName, challengeJson);
		else FgPasskeyGet(HostObjectName, challengeJson);
#else
		_onPasskey = null;
		callback?.Invoke(null, "Passkeys require a supported browser");
#endif
	}

	public void OnPasskeyCompleted(string requestJson)
	{
		Action<string, string> callback = _onPasskey;
		_onPasskey = null;
		callback?.Invoke(requestJson, null);
	}

	public void OnPasskeyFailed(string message)
	{
		Action<string, string> callback = _onPasskey;
		_onPasskey = null;
		callback?.Invoke(null, string.IsNullOrEmpty(message) ? "Passkey verification failed" : message);
	}

	public void OnPasskeyCancelled(string _)
	{
		Action<string, string> callback = _onPasskey;
		_onPasskey = null;
		callback?.Invoke(null, null);
	}

	// Invoked from FgAccountForm.jslib via SendMessage.
	public void OnAccountFormSubmitted(string payload)
	{
		Action<Mode, string, string> callback = _onSubmit;
		if (callback == null)
		{
			return;
		}
		Submission submission;
		try
		{
			submission = JsonUtility.FromJson<Submission>(payload);
		}
		catch (Exception)
		{
			Fail("Could not read the form");
			return;
		}
		if (submission.intent == 0 || submission.intent == 1)
		{
			callback((Mode)submission.intent, submission.username, submission.password);
			return;
		}

		RankedApi api = RankedApi.Instance;
		Action<string> done = failure =>
		{
			if (failure != null) Fail(failure);
			else Refresh();
		};
		Action refreshPasskeys = () => api.ListAccountPasskeys((passkeys, failure) =>
		{
			if (failure != null) Fail(failure);
			else Refresh(null, null, passkeys);
		});
		switch (submission.intent)
		{
			case 2:
				api.RenameAccount(submission.display_name, done);
				break;
			case 3:
				api.ChangePassword(submission.current_password, submission.new_password, done);
				break;
			case 4:
				api.ListAccountSessions((sessions, failure) =>
				{
					if (failure != null) Fail(failure);
					else Refresh(null, sessions);
				});
				break;
			case 5:
				api.SignOut(done);
				break;
			case 6:
				api.SignOutAll(done);
				break;
			case 7:
				api.DeleteAccount(done);
				break;
			case 8:
				api.SignOutSession(submission.session_id, submission.session_current, failure =>
				{
					if (failure != null) { Fail(failure); return; }
					if (submission.session_current) { Refresh(); return; }
					api.ListAccountSessions((sessions, listFailure) =>
					{
						if (listFailure != null) Fail(listFailure);
						else Refresh(null, sessions);
					});
				});
				break;
			case 9:
				api.RenameUsername(submission.new_username, done);
				break;
			case 10:
				api.AddPasskey(failure =>
				{
					if (failure != null) Fail(failure);
					else refreshPasskeys();
				});
				break;
			case 11:
				refreshPasskeys();
				break;
			case 12:
				api.RenamePasskey(submission.credential_id, submission.passkey_name, failure =>
				{
					if (failure != null) Fail(failure);
					else refreshPasskeys();
				});
				break;
			case 13:
				api.DeletePasskey(submission.credential_id, failure =>
				{
					if (failure != null) Fail(failure);
					else refreshPasskeys();
				});
				break;
			case 14:
				api.LoginPasskey(done);
				break;
			default:
				Fail("Unknown account action");
				break;
		}
	}

	public void OnAccountFormCancelled(string _)
	{
		Action callback = _onCancel;
		IsOpen = false;
		_openGeneration++;
		_managedRefreshInFlight = false;
		_managedRefreshQueued = false;
		RankedApi.AccountChanged -= HandleAccountChanged;
		_onSubmit = null;
		_onCancel = null;
#if UNITY_WEBGL && !UNITY_EDITOR
		WebGLInput.captureAllKeyboardInput = true;
#endif
		callback?.Invoke();
	}
}
