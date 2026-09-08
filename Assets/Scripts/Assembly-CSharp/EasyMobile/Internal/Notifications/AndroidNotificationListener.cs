using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using EasyMobile.Internal.Notifications.Android;
using Firebase.Messaging;
using UnityEngine;

namespace EasyMobile.Internal.Notifications
{
	internal class AndroidNotificationListener : MonoBehaviour, INotificationListener
	{
		[CompilerGenerated]
		private sealed class _003C_003Ec__DisplayClass22_0
		{
			public AndroidNotificationResponse response;

			public bool isForeground;

			public AndroidNotificationListener _003C_003E4__this;

			internal void _003CCRRaiseLocalNotificationEvent_003Eb__0()
			{
			}
		}

		[CompilerGenerated]
		private sealed class _003CCRRaiseLocalNotificationEvent_003Ed__22 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public AndroidNotificationResponse response;

			public bool isForeground;

			public AndroidNotificationListener _003C_003E4__this;

			private _003C_003Ec__DisplayClass22_0 _003C_003E8__1;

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
			public _003CCRRaiseLocalNotificationEvent_003Ed__22(int _003C_003E1__state)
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

		private const string ANDROID_NOTIFICATION_LISTENER_GAMEOBJECT = "EM_AndroidNotificationListener";

		private static AndroidNotificationListener sInstance;

		[CompilerGenerated]
		private Action<LocalNotification> m_LocalNotificationOpened;

		[CompilerGenerated]
		private Action<RemoteNotification> m_RemoteNotificationOpened;

		public string Name => null;

		public NativeNotificationHandler NativeNotificationFromForegroundHandler => null;

		public NativeNotificationHandler NativeNotificationFromBackgroundHandler => null;

		public Action<MessageReceivedEventArgs> OnFirebaseNotificationReceived => null;

		public event Action<LocalNotification> LocalNotificationOpened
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

		public event Action<RemoteNotification> RemoteNotificationOpened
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

		internal static AndroidNotificationListener GetListener()
		{
			return null;
		}

		private void Awake()
		{
		}

		private void OnDisable()
		{
		}

		private void _OnLocalNotificationFromForeground(string jsonResponse)
		{
		}

		private void _OnLocalNotificationFromBackground(string jsonResponse)
		{
		}

		private void InternalOnLocalNotificationHandler(bool isForeground, string jsonResponse)
		{
		}

		[IteratorStateMachine(typeof(_003CCRRaiseLocalNotificationEvent_003Ed__22))]
		private IEnumerator CRRaiseLocalNotificationEvent(AndroidNotificationResponse response, bool isForeground)
		{
			return null;
		}

		private void HandleOnFirebaseNotificationReceived(MessageReceivedEventArgs receivedMessage)
		{
		}
	}
}
