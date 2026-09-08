using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;

namespace EasyMobile.Internal.Privacy
{
	public class EditorConsentDialogToggleUI : MonoBehaviour
	{
		[CompilerGenerated]
		private sealed class _003CAnimateDescriptionCoroutine_003Ed__32 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public EditorConsentDialogToggleUI _003C_003E4__this;

			public float targetHeight;

			private float _003CcurrentLerpValue_003E5__2;

			private float _003CstartHeight_003E5__3;

			object IEnumerator<object>.Current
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
			public _003CAnimateDescriptionCoroutine_003Ed__32(int _003C_003E1__state)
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

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}
		}

		[SerializeField]
		private Button expandButton;

		[SerializeField]
		private EditorConsentDialogToggleSwitch toggle;

		[SerializeField]
		private EditorConsentDialogClickableText descriptionText;

		[SerializeField]
		private Text title;

		[SerializeField]
		private Image expandArrow;

		[SerializeField]
		private Sprite collapseIcon;

		[SerializeField]
		private Sprite expandIcon;

		[SerializeField]
		private LayoutElement descriptionLayout;

		[SerializeField]
		private float expandAnimationDuration;

		public Action<string, bool> OnToggleStateUpdated;

		private Coroutine expandCoroutine;

		public bool IsDescriptionExpanded { get; set; }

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

		public float ExpandAnimationDuration
		{
			get
			{
				return 0f;
			}
			set
			{
			}
		}

		protected virtual void Awake()
		{
		}

		protected virtual void OnValidate()
		{
		}

		public void UpdateSettings(ConsentDialog.Toggle toggleData)
		{
		}

		public void ExpandDescription()
		{
		}

		public void CollapseDescription()
		{
		}

		public void ToggleDescription()
		{
		}

		public void UpdateTitle(string text)
		{
		}

		public void UpdateDescription(string text)
		{
		}

		private void SetupToggle(ConsentDialog.Toggle toggleData)
		{
		}

		private void SetupExpandButton()
		{
		}

		private void AnimateDescription(float targetHeight)
		{
		}

		[IteratorStateMachine(typeof(_003CAnimateDescriptionCoroutine_003Ed__32))]
		private IEnumerator AnimateDescriptionCoroutine(float targetHeight)
		{
			return null;
		}
	}
}
