using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace EasyMobile.Internal.Privacy
{
	internal class UnsupportedConsentDialog : IPlatformConsentDialog
	{
		private const string UNSUPPORTED_MSG = "Consent dialog is not supported on this platform.";

		[CompilerGenerated]
		private Action<IPlatformConsentDialog, string, bool> m_ToggleStateUpdated;

		[CompilerGenerated]
		private Action<IPlatformConsentDialog, string, Dictionary<string, bool>> m_Completed;

		[CompilerGenerated]
		private Action<IPlatformConsentDialog> m_Dismissed;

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
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<IPlatformConsentDialog> Dismissed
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

		public bool IsShowing()
		{
			return false;
		}

		public void Show(string title, string content, bool isDimissible)
		{
		}

		public void SetButtonInteractable(string buttonId, bool interactble)
		{
		}

		public void SetToggleIsOn(string toggleId, bool isOn, bool animated)
		{
		}

		public void SetToggleInteractable(string toggleId, bool interactable)
		{
		}
	}
}
