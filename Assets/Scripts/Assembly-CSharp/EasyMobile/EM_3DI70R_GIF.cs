using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;

namespace EasyMobile
{
	public class EM_3DI70R_GIF
	{
		public class DecodeRequest
		{
			private struct FrameData
			{
				public Color32[] colors;

				public float delay;
			}

			private struct DecodeProcParams
			{
				public MainThreadRunner runner;

				public string filePath;

				public int frameToRead;
			}

			private class MainThreadRunner : MonoBehaviour
			{
				[CompilerGenerated]
				private sealed class _003CQueueWatchCR_003Ed__3 : IEnumerator<object>, IEnumerator, IDisposable
				{
					private int _003C_003E1__state;

					private object _003C_003E2__current;

					public MainThreadRunner _003C_003E4__this;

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
					public _003CQueueWatchCR_003Ed__3(int _003C_003E1__state)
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

				private Queue<Action> callbackQueue;

				private object _queueLock;

				private void Awake()
				{
				}

				[IteratorStateMachine(typeof(_003CQueueWatchCR_003Ed__3))]
				private IEnumerator QueueWatchCR()
				{
					return null;
				}

				private void ProccessRequestQueue()
				{
				}

				public void RunInMainThread(Action callback)
				{
				}

				public void DestroySelf()
				{
				}
			}

			[CompilerGenerated]
			private Action m_Completed;

			private bool requestLaunched;

			private string error;

			private AnimatedClip animatedClip;

			private bool isCompleted;

			private readonly string filePath;

			public int frameToRead;

			public System.Threading.ThreadPriority threadPriority;

			public bool IsCompleted
			{
				get
				{
					return false;
				}
				private set
				{
				}
			}

			public string Error => null;

			public bool HasError => false;

			public AnimatedClip AnimatedClip => null;

			public event Action Completed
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

			public DecodeRequest(string filePath)
			{
			}

			public void Request()
			{
			}

			private void DecodeProc(object param)
			{
			}
		}
	}
}
