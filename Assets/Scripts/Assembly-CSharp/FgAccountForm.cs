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
	}

#if UNITY_WEBGL && !UNITY_EDITOR
	[DllImport("__Internal")]
	private static extern int FgAccountFormSupported();

	[DllImport("__Internal")]
	private static extern void FgAccountFormOpen(string objectName, int mode, string username);

	[DllImport("__Internal")]
	private static extern void FgAccountFormFail(string message);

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
		FgAccountFormOpen(HostObjectName, (int)mode, presetUsername ?? string.Empty);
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
		callback((Mode)submission.intent, submission.username, submission.password);
	}

	public void OnAccountFormCancelled(string _)
	{
		Action callback = _onCancel;
		IsOpen = false;
		_onSubmit = null;
		_onCancel = null;
		callback?.Invoke();
	}
}
