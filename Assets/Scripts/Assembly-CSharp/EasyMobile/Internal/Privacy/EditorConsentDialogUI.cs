using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;

namespace EasyMobile.Internal.Privacy
{
	public class EditorConsentDialogUI : MonoBehaviour
	{
		[SerializeField]
		private RectTransform rootTransform;

		[SerializeField]
		private RectTransform contentParent;

		[SerializeField]
		private Text titleText;

		[SerializeField]
		private Button backButton;

		[SerializeField]
		[Header("Prefabs")]
		private EditorConsentDialogToggleUI togglePrefab;

		[SerializeField]
		private EditorConsentDialogClickableText plainTextPrefab;

		[SerializeField]
		private EditorConsentDialogButtonUI buttonPrefab;

		[CompilerGenerated]
		private Action<string, Dictionary<string, bool>> m_OnCompleteted;

		[CompilerGenerated]
		private Action m_OnDismissed;

		[CompilerGenerated]
		private Action<string, bool> m_OnToggleStateUpdated;

		private Dictionary<string, EditorConsentDialogButtonUI> createdButtons;

		private Dictionary<string, EditorConsentDialogToggleUI> createdToggles;

		public RectTransform RectTransform => null;

		public bool IsShowing { get; set; }

		public bool IsDismissible { get; set; }

		public bool IsConstructed { get; set; }

		public event Action<string, Dictionary<string, bool>> OnCompleteted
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

		public event Action OnDismissed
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

		public event Action<string, bool> OnToggleStateUpdated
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

		protected virtual void Awake()
		{
		}

		protected virtual void Start()
		{
		}

		protected virtual void Update()
		{
		}

		public void SetButtonInteractable(string buttonId, bool interactble)
		{
		}

		public EditorConsentDialogUI Construct(string title, bool isDimissible)
		{
			return null;
		}

		public void Show()
		{
		}

		public void Hide()
		{
		}

		public void Dismiss()
		{
		}

		public EditorConsentDialogClickableText AddPlainText(string text)
		{
			return null;
		}

		public EditorConsentDialogButtonUI AddButton(ConsentDialog.Button buttonData)
		{
			return null;
		}

		public EditorConsentDialogToggleUI AddToggle(ConsentDialog.Toggle toggleData)
		{
			return null;
		}

		private Dictionary<string, bool> GetTogglesResult()
		{
			return null;
		}
	}
}
