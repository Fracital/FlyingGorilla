using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;

namespace EasyMobile
{
	[RequireComponent(typeof(RawImage))]
	[DisallowMultipleComponent]
	[AddComponentMenu("Easy Mobile/Clip Player (UI)")]
	public class ClipPlayerUI : MonoBehaviour, IClipPlayer
	{
		[CompilerGenerated]
		private sealed class _003CCRPlay_003Ed__14 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public AnimatedClip clip;

			public ClipPlayerUI _003C_003E4__this;

			public float startDelay;

			public bool loop;

			private float _003CtimePerFrame_003E5__2;

			private bool _003ChasDelayed_003E5__3;

			private int _003Ci_003E5__4;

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
			public _003CCRPlay_003Ed__14(int _003C_003E1__state)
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
		private ClipPlayerScaleMode _scaleMode;

		private RawImage rawImage;

		private RectTransform rt;

		private IEnumerator playCoroutine;

		private bool isPaused;

		public ClipPlayerScaleMode ScaleMode
		{
			get
			{
				return ClipPlayerScaleMode.None;
			}
			set
			{
			}
		}

		private void Awake()
		{
		}

		public void Play(AnimatedClip clip, float startDelay = 0f, bool loop = true)
		{
		}

		public void Pause()
		{
		}

		public void Resume()
		{
		}

		public void Stop()
		{
		}

		private void Resize(AnimatedClip clip)
		{
		}

		[IteratorStateMachine(typeof(_003CCRPlay_003Ed__14))]
		private IEnumerator CRPlay(AnimatedClip clip, float startDelay, bool loop)
		{
			return null;
		}
	}
}
