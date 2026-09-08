namespace EasyMobile
{
	public class Notification
	{
		public readonly string id;

		public readonly string actionId;

		public readonly NotificationContent content;

		public readonly bool isAppInForeground;

		public readonly bool isOpened;

		public Notification(string notificationId, string actionId, NotificationContent content, bool isForeground, bool isOpened)
		{
		}
	}
}
