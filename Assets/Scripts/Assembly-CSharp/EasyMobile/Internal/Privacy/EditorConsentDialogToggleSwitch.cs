using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace EasyMobile.Internal.Privacy
{
	[RequireComponent(typeof(RectTransform))]
	public class EditorConsentDialogToggleSwitch : Selectable, IEventSystemHandler, IPointerClickHandler, ISubmitHandler, ICanvasElement
	{
		[Serializable]
		public class ToggleEvent : UnityEvent<bool>
		{
		}

		[CompilerGenerated]
		private sealed class _003CSwitchCoroutine_003Ed__39 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public EditorConsentDialogToggleSwitch _003C_003E4__this;

			public bool isOn;

			public Vector2 targetPosition;

			private float _003CcurrentLerpValue_003E5__2;

			private Vector2 _003CstartPosition_003E5__3;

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
			public _003CSwitchCoroutine_003Ed__39(int _003C_003E1__state)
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

		[Header("Custom settings")]
		[SerializeField]
		private Image switchObject;

		[SerializeField]
		private Image background;

		[FormerlySerializedAs("m_IsActive")]
		[SerializeField]
		private bool m_IsOn;

		[Tooltip("Position of the \"SwitchObject\" when this toggle is on.")]
		[SerializeField]
		private Vector2 isOnPosition;

		[Tooltip("Position of the \"SwitchObject\" when this toggle is off.")]
		[SerializeField]
		private Vector2 isOffPosition;

		[SerializeField]
		private float animationDuration;

		[Space]
		[SerializeField]
		[Tooltip("Change switch and background color when toggle state is changed?")]
		private bool toggleColor;

		[SerializeField]
		private Color switchOnColor;

		[SerializeField]
		private Color switchOffColor;

		[SerializeField]
		private Color backgroundOnColor;

		[SerializeField]
		private Color backgroundOffColor;

		[SerializeField]
		private ToggleEvent onValueChanged;

		private Coroutine switchCoroutine;

		private RectTransform switchTransform;

		public ToggleEvent OnValueChanged => null;

		public bool isOn
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool ShouldToggleColor
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public float AnimationDuration
		{
			get
			{
				return 0f;
			}
			set
			{
			}
		}

		Transform ICanvasElement.transform => null;

		protected override void Awake()
		{
		}

		protected override void OnDisable()
		{
		}

		protected override void OnEnable()
		{
		}

		protected override void Start()
		{
		}

		public virtual void OnPointerClick(PointerEventData eventData)
		{
		}

		public virtual void OnSubmit(BaseEventData eventData)
		{
		}

		public virtual void Rebuild(CanvasUpdate executing)
		{
		}

		public void Toggle()
		{
		}

		public void LayoutComplete()
		{
		}

		public void GraphicUpdateComplete()
		{
		}

		private void PlayEffect()
		{
		}

		private void Set(bool value)
		{
		}

		private void Set(bool value, bool sendCallback)
		{
		}

		[IteratorStateMachine(typeof(_003CSwitchCoroutine_003Ed__39))]
		private IEnumerator SwitchCoroutine(Vector2 targetPosition, bool isOn)
		{
			return null;
		}

		private void UpdateColor(bool isOn)
		{
		}

		bool ICanvasElement.IsDestroyed()
		{
			return false;
		}
	}
}
