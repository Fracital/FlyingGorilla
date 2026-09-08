using System;
using Firebase.Messaging;

namespace EasyMobile.Internal.Notifications
{
	internal interface INotificationListener
	{
		string Name { get; }

		NativeNotificationHandler NativeNotificationFromForegroundHandler { get; }

		NativeNotificationHandler NativeNotificationFromBackgroundHandler { get; }

		Action<MessageReceivedEventArgs> OnFirebaseNotificationReceived { get; }

		event Action<LocalNotification> LocalNotificationOpened;

		event Action<RemoteNotification> RemoteNotificationOpened;
	}
}
