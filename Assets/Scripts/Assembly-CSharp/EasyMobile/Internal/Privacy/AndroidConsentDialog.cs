using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasyMobile.Internal.Privacy
{
	internal class AndroidConsentDialog : IPlatformConsentDialog
	{
		[Serializable]
		internal struct ClosedEventParam
		{
			public string clickedButtonId;

			public ToggleResult[] toggles;

			public override string ToString()
			{
				return null;
			}

			public Dictionary<string, bool> GetTogglesAsDictionary()
			{
				return null;
			}
		}

		[Serializable]
		internal struct ToggleResult
		{
			public string id;

			public bool state;
		}

		private static AndroidConsentDialog sInstance;

		internal static string FacadeClassName;

		internal static string ShowDialogMethodName;

		internal static string SetButtonInteractableMethodName;

		internal static string SetToggleIsOnMethodName;

		internal static string SetToggleInteractableMethodName;

		[CompilerGenerated]
		private Action<IPlatformConsentDialog, string, Dictionary<string, bool>> m_mCompleted;

		[CompilerGenerated]
		private Action<IPlatformConsentDialog> m_mDismissed;

		private AndroidJavaObject mAndroidJavaObject;

		private NativeConsentDialogListener mListener;

		private bool mIsShowing;

		[CompilerGenerated]
		private Action<IPlatformConsentDialog, string, bool> m_ToggleStateUpdated;

		internal static AndroidConsentDialog Instance => null;

		private event Action<IPlatformConsentDialog, string, Dictionary<string, bool>> mCompleted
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

		private event Action<IPlatformConsentDialog> mDismissed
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

		public event Action<IPlatformConsentDialog, string, bool> ToggleStateUpdated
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

		public event Action<IPlatformConsentDialog, string, Dictionary<string, bool>> Completed
		{
			add
			{
			}
			remove
			{
			}
		}

		public event Action<IPlatformConsentDialog> Dismissed
		{
			add
			{
			}
			remove
			{
			}
		}

		private AndroidConsentDialog()
		{
		}

		private void OnNativeToggleStateUpdated(string toggleId, bool isOn)
		{
		}

		private void OnNativeDialogCompleted(string jsonResult)
		{
		}

		private void OnNativeDialogDismissed()
		{
		}

		public void Show(string title, string content, bool isDismissible)
		{
		}

		public void SetButtonInteractable(string id, bool interactable)
		{
		}

		public void SetToggleInteractable(string toggleId, bool interactable)
		{
		}

		public void SetToggleIsOn(string toggleId, bool isOn, bool animated)
		{
		}

		public bool IsShowing()
		{
			return false;
		}
	}
}
