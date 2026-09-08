using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using EasyMobile.Internal.Notifications;
using UnityEngine;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	public class Notifications : MonoBehaviour
	{
		[CompilerGenerated]
		private sealed class _003CCRAutoInit_003Ed__46 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public float delay;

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
			public _003CCRAutoInit_003Ed__46(int _003C_003E1__state)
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

		private const string LOCAL_NOTIF_ID_PREFIX = "";

		private const string LOCAL_NOTIF_CURRENT_ID_PPKEY = "EM_LOCAL_NOTIF_CURRENT_ID";

		[CompilerGenerated]
		private static Action<string> m_PushTokenReceived;

		[CompilerGenerated]
		private static Action<RemoteNotification> m_RemoteNotificationOpened;

		[CompilerGenerated]
		private static Action<LocalNotification> m_LocalNotificationOpened;

		private static ILocalNotificationClient sLocalNotificationClient;

		private static INotificationListener sListener;

		private static bool sIsInitialized;

		public static Notifications Instance { get; private set; }

		public static PushNotificationProvider CurrentPushNotificationService => PushNotificationProvider.None;

		public static string PushToken { get; private set; }

		private static ILocalNotificationClient LocalNotificationClient => null;

		public static ConsentStatus DataPrivacyConsent => ConsentStatus.Unknown;

		public static event Action<string> PushTokenReceived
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

		public static event Action<RemoteNotification> RemoteNotificationOpened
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

		public static event Action<LocalNotification> LocalNotificationOpened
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

		public static event Action<ConsentStatus> DataPrivacyConsentUpdated
		{
			add
			{
			}
			remove
			{
			}
		}

		public static void Init()
		{
		}

		public static bool IsInitialized()
		{
			return false;
		}

		public static string ScheduleLocalNotification(DateTime triggerDate, NotificationContent content)
		{
			return null;
		}

		public static string ScheduleLocalNotification(TimeSpan delay, NotificationContent content)
		{
			return null;
		}

		public static string ScheduleLocalNotification(TimeSpan delay, NotificationContent content, NotificationRepeat repeat)
		{
			return null;
		}

		public static void GetPendingLocalNotifications(Action<NotificationRequest[]> callback)
		{
		}

		public static void CancelPendingLocalNotification(string id)
		{
		}

		public static void CancelAllPendingLocalNotifications()
		{
		}

		public static void ClearAllDeliveredNotifications()
		{
		}

		public static int GetAppIconBadgeNumber()
		{
			return 0;
		}

		public static void SetAppIconBadgeNumber(int value)
		{
		}

		public static void GrantDataPrivacyConsent()
		{
		}

		public static void RevokeDataPrivacyConsent()
		{
		}

		private void Awake()
		{
		}

		private void Start()
		{
		}

		[IteratorStateMachine(typeof(_003CCRAutoInit_003Ed__46))]
		private IEnumerator CRAutoInit(float delay)
		{
			return null;
		}

		private static ConsentStatus GetApplicableDataPrivacyConsent()
		{
			return ConsentStatus.Unknown;
		}

		private static INotificationListener GetNotificationListener()
		{
			return null;
		}

		private static ILocalNotificationClient GetLocalNotificationClient()
		{
			return null;
		}

		private static string NextLocalNotificationId()
		{
			return null;
		}

		private static void InternalOnLocalNotificationOpened(LocalNotification delivered)
		{
		}

		private static void InternalOnRemoteNotificationOpened(RemoteNotification delivered)
		{
		}
	}
}
