namespace EasyMobile
{
	public class LocalNotification : Notification
	{
		public LocalNotification(string notificationId, string actionId, NotificationContent content, bool isForeground, bool isOpened)
			: base(null, null, null, isForeground: false, isOpened: false)
		{
		}
	}
}
