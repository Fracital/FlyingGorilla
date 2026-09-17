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
	}

	[Serializable]
	private sealed class SessionList
	{
		public RankedApi.AccountSession[] sessions;
	}

#if UNITY_WEBGL && !UNITY_EDITOR
	[DllImport("__Internal")]
	private static extern int FgAccountFormSupported();

	[DllImport("__Internal")]
	private static extern void FgAccountFormOpen(string objectName, int mode, string username, string accountJson);

	[DllImport("__Internal")]
	private static extern void FgAccountFormFail(string message);

	[DllImport("__Internal")]
	private static extern void FgAccountFormUpdate(string accountJson, string sessionsJson, string message);

	[DllImport("__Internal")]
	private static extern void FgAccountFormClose();
#endif

	private static FgAccountForm _instance;
	private static Action<Mode, string, string> _onSubmit;
	private static Action _onCancel;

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

	public static void Refresh(string message = null, RankedApi.AccountSession[] sessions = null)
	{
		if (!IsOpen)
		{
			return;
		}
#if UNITY_WEBGL && !UNITY_EDITOR
		string sessionJson = sessions == null ? string.Empty : JsonUtility.ToJson(new SessionList { sessions = sessions });
		FgAccountFormUpdate(JsonUtility.ToJson(RankedApi.Instance.GetAccountHubSnapshot()), sessionJson, message ?? string.Empty);
#endif
	}

	public static void Close()
	{
		if (!IsOpen)
		{
			return;
		}
		IsOpen = false;
		_onSubmit = null;
		_onCancel = null;
#if UNITY_WEBGL && !UNITY_EDITOR
		FgAccountFormClose();
		WebGLInput.captureAllKeyboardInput = true;
#endif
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
		Action<string, string> done = (failure, message) =>
		{
			if (failure != null) Fail(failure);
			else Refresh(message);
		};
		switch (submission.intent)
		{
			case 2:
				api.RenameAccount(submission.display_name, failure => done(failure, "Display name updated"));
				break;
			case 3:
				api.ChangePassword(submission.current_password, submission.new_password, failure => done(failure, "Password changed"));
				break;
			case 4:
				api.ListAccountSessions((sessions, failure) =>
				{
					if (failure != null) Fail(failure);
					else Refresh(null, sessions);
				});
				break;
			case 5:
				api.SignOut(failure => done(failure, "Signed out"));
				break;
			case 6:
				api.SignOutAll(failure => done(failure, "Signed out on all devices"));
				break;
			case 7:
				api.DeleteAccount(failure => done(failure, "Account deleted"));
				break;
			case 8:
				api.SignOutSession(submission.session_id, submission.session_current, failure =>
				{
					if (failure != null) { Fail(failure); return; }
					if (submission.session_current) { Refresh("Signed out"); return; }
					api.ListAccountSessions((sessions, listFailure) =>
					{
						if (listFailure != null) Fail(listFailure);
						else Refresh("Device signed out", sessions);
					});
				});
				break;
			case 9:
				api.RenameUsername(submission.new_username, failure => done(failure, "Username updated"));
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
		_onSubmit = null;
		_onCancel = null;
#if UNITY_WEBGL && !UNITY_EDITOR
		WebGLInput.captureAllKeyboardInput = true;
#endif
		callback?.Invoke();
	}
}
