using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using EasyMobile.Internal;
using EasyMobile.Internal.Privacy;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class ConsentDialog
	{
		[Serializable]
		public class Toggle
		{
			[SerializeField]
			private string id;

			[SerializeField]
			private string title;

			[SerializeField]
			private string onDescription;

			[SerializeField]
			private string offDescription;

			[SerializeField]
			private bool isOn;

			[SerializeField]
			private bool interactable;

			[SerializeField]
			private bool shouldToggleDescription;

			public string Id => null;

			public string Title
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public string Description => null;

			public string OnDescription
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public string OffDescription
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public bool IsOn
			{
				get
				{
					return false;
				}
				set
				{
				}
			}

			public bool IsInteractable
			{
				get
				{
					return false;
				}
				set
				{
				}
			}

			public bool ShouldToggleDescription
			{
				get
				{
					return false;
				}
				set
				{
				}
			}

			public Toggle(string id)
			{
			}

			public override string ToString()
			{
				return null;
			}
		}

		[Serializable]
		public class Button
		{
			[SerializeField]
			private string id;

			[SerializeField]
			private string title;

			[SerializeField]
			private bool interactable;

			[SerializeField]
			private Color titleColor;

			[SerializeField]
			private Color backgroundColor;

			[SerializeField]
			private Color uninteractableTitleColor;

			[SerializeField]
			private Color uninteractableBackgroundColor;

			public string Id => null;

			public string Title
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public bool IsInteractable
			{
				get
				{
					return false;
				}
				set
				{
				}
			}

			public Color TitleColor
			{
				get
				{
					return default;
				}
				set
				{
				}
			}

			public Color DisabledTitleColor
			{
				get
				{
					return default;
				}
				set
				{
				}
			}

			public Color BodyColor
			{
				get
				{
					return default;
				}
				set
				{
				}
			}

			public Color DisabledBodyColor
			{
				get
				{
					return default;
				}
				set
				{
				}
			}

			public Button(string id)
			{
			}

			public Color GetCurrentTitleColor()
			{
				return default;
			}

			public Color GetCurrentBodyColor()
			{
				return default;
			}

			public override string ToString()
			{
				return null;
			}
		}

		public class CompletedResults
		{
			public string buttonId;

			public Dictionary<string, bool> toggleValues;
		}

		public delegate void CompletedHandler(ConsentDialog dialog, CompletedResults results);

		public delegate void ToggleStateUpdatedHandler(ConsentDialog dialog, string toggleId, bool isOn);

		[CompilerGenerated]
		private sealed class _003CGetAllUrlsInContent_003Ed__57 : IEnumerable<string>, IEnumerable, IEnumerator<string>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private string _003C_003E2__current;

			private int _003C_003El__initialThreadId;

			public ConsentDialog _003C_003E4__this;

			private IEnumerator _003C_003E7__wrap1;

			string IEnumerator<string>.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			object IEnumerator.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			[DebuggerHidden]
			public _003CGetAllUrlsInContent_003Ed__57(int _003C_003E1__state)
			{
			}

			[DebuggerHidden]
			void IDisposable.Dispose()
			{
			}

			private bool MoveNext()
			{
				return false;
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			private void _003C_003Em__Finally1()
			{
			}

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}

			[DebuggerHidden]
			IEnumerator<string> IEnumerable<string>.GetEnumerator()
			{
				return null;
			}

			[DebuggerHidden]
			IEnumerator IEnumerable.GetEnumerator()
			{
				return null;
			}
		}

		public const string TogglePattern = "</EM_CONSENT_TOGGLE. ";

		public const string ButtonPattern = "</EM_CONSENT_BUTTON. ";

		public const string ToggleSearchPattern = "</EM_CONSENT_TOGGLE. Id = (.*?)>";

		public const string ButtonSearchPattern = "</EM_CONSENT_BUTTON. Id = (.*?)>";

		public const string UrlPattern = "https?:\\/\\/(www\\.)?[-a-zA-Z0-9@:%._\\+~#=]{2,256}\\.[a-z]{2,6}\\b([-a-zA-Z0-9@:%_\\+.~#?&//=]*)";

		[SerializeField]
		private string mContent;

		[SerializeField]
		[Rename("Title")]
		private string mTitle;

		[SerializeField]
		[Rename("Toggles")]
		private Toggle[] mToggles;

		[SerializeField]
		[Rename("Action Buttons")]
		private Button[] mActionButtons;

		[CompilerGenerated]
		private ToggleStateUpdatedHandler m_ToggleStateUpdated;

		[CompilerGenerated]
		private CompletedHandler m_Completed;

		[CompilerGenerated]
		private Action<ConsentDialog> m_Dismissed;

		private static IPlatformConsentDialog sPlatformDialog;

		public static ConsentDialog ActiveDialog { get; private set; }

		public bool IsShowing => false;

		public string Title
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string Content
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Toggle[] Toggles
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Button[] ActionButtons
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		private static IPlatformConsentDialog PlatformDialog => null;

		public event ToggleStateUpdatedHandler ToggleStateUpdated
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

		public event CompletedHandler Completed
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

		public event Action<ConsentDialog> Dismissed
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

		public static bool IsShowingAnyDialog()
		{
			return false;
		}

		public void Show(bool isDismissible = false)
		{
		}

		public void AppendText(string text)
		{
		}

		public void AppendToggle(Toggle toggle)
		{
		}

		public void AppendButton(Button button)
		{
		}

		public void RemoveToggle(string toggleId)
		{
		}

		public void RemoveButton(string buttonId)
		{
		}

		public Toggle FindToggleWithId(string id)
		{
			return null;
		}

		public Button FindButtonWithId(string id)
		{
			return null;
		}

		public void SetButtonInteractable(string buttonId, bool interactable)
		{
		}

		public void SetToggleInteractable(string toggleId, bool interactable)
		{
		}

		public void SetToggleIsOn(string toggleId, bool isOn, bool animated = true)
		{
		}

		[IteratorStateMachine(typeof(_003CGetAllUrlsInContent_003Ed__57))]
		public IEnumerable<string> GetAllUrlsInContent()
		{
			return null;
		}

		public List<string> GetSplittedContents()
		{
			return null;
		}

		public List<string> GetAllToggleIds()
		{
			return null;
		}

		public List<string> GetAllButtonIds()
		{
			return null;
		}

		public static bool IsTogglePattern(string source)
		{
			return false;
		}

		public static bool IsButtonPattern(string source)
		{
			return false;
		}

		public static string SearchForIdInTogglePattern(string source)
		{
			return null;
		}

		public static string SearchForIdInButtonPattern(string source)
		{
			return null;
		}

		private List<string> GetAllPatternsInContent()
		{
			return null;
		}

		private Dictionary<int, string> IndexesOf(string source, string value)
		{
			return null;
		}

		private List<string> SearchPatternInContent(string regexPattern)
		{
			return null;
		}

		private void OnNativeToggleStateUpdated(IPlatformConsentDialog platformDialog, string toggleId, bool isOn)
		{
		}

		private void OnNativeDialogCompleted(IPlatformConsentDialog platformDialog, string buttonId, Dictionary<string, bool> toggles)
		{
		}

		private void OnNativeDialogDismissed(IPlatformConsentDialog platformDialog)
		{
		}

		private void AssignAsActiveDialog()
		{
		}

		private void ResignAsActiveDialog()
		{
		}
	}
}
