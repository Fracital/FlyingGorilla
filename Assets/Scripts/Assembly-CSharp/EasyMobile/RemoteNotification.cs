namespace EasyMobile
{
	public class RemoteNotification : Notification
	{
		public readonly OneSignalNotificationPayload oneSignalPayload;

		public readonly FirebaseMessage firebasePayload;

		public RemoteNotification(string notificationId, string actionId, NotificationContent content, bool isForeground, bool isOpened)
			: base(null, null, null, isForeground: false, isOpened: false)
		{
		}

		public RemoteNotification(string actionId, OneSignalNotificationPayload payload, bool isForeground, bool isOpened)
			: base(null, null, null, isForeground: false, isOpened: false)
		{
		}

		public RemoteNotification(string actionId, FirebaseMessage payload, bool isForeground, bool isOpened)
			: base(null, null, null, isForeground: false, isOpened: false)
		{
		}
	}
}
