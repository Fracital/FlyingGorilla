using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasyMobile.Internal.Privacy
{
	internal class NativeConsentDialogListener : MonoBehaviour
	{
		private const string NATIVE_CONSENT_DIALOG_LISTENER_GO = "EM_NativeConsentDialogListener";

		private static NativeConsentDialogListener sInstance;

		[CompilerGenerated]
		private Action<string, bool> m_ToggleStateUpdated;

		[CompilerGenerated]
		private Action<string> m_DialogCompleted;

		[CompilerGenerated]
		private Action m_DialogDismissed;

		public string ListenerName => null;

		public string ToggleBecameOnHandlerName => null;

		public string ToggleBecameOffHandlerName => null;

		public string DialogCompletedHandlerName => null;

		public string DialogDismissedHandlerName => null;

		public event Action<string, bool> ToggleStateUpdated
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<string> DialogCompleted
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action DialogDismissed
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		private void Awake()
		{
		}

		private void OnDestroy()
		{
		}

		public static NativeConsentDialogListener GetListener()
		{
			return null;
		}

		private void _OnNativeToggleBecameOn(string toggleId)
		{
		}

		private void _OnNativeToggleBecameOff(string toggleId)
		{
		}

		private void _OnNativeDialogCompleted(string jsonResults)
		{
		}

		private void _OnNativeDialogDismissed(string s)
		{
		}
	}
}
