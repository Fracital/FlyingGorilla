using System;
using System.Runtime.CompilerServices;
using Firebase.Messaging;

namespace EasyMobile.Internal.Notifications
{
	internal class UnsupportedNotificationListener : INotificationListener
	{
		private static UnsupportedNotificationListener sInstance;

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

		internal static UnsupportedNotificationListener GetListener()
		{
			return null;
		}
	}
}
