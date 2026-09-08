using System;

namespace EasyMobile.Internal.Notifications
{
	internal class UnsupportedLocalNotificationClient : ILocalNotificationClient
	{
		private const string UNSUPPORTED_MESSAGE = "Notifications are not supported on this platform.";

		public void Init(NotificationsSettings settings, INotificationListener listener)
		{
		}

		public bool IsInitialized()
		{
			return false;
		}

		public void ScheduleLocalNotification(string id, DateTime triggerDate, NotificationContent content)
		{
		}

		public void ScheduleLocalNotification(string id, TimeSpan delay, NotificationContent content)
		{
		}

		public void ScheduleLocalNotification(string id, TimeSpan delay, NotificationContent content, NotificationRepeat repeat)
		{
		}

		public void GetPendingLocalNotifications(Action<NotificationRequest[]> callback)
		{
		}

		public void CancelPendingLocalNotification(string id)
		{
		}

		public void CancelAllPendingLocalNotifications()
		{
		}

		public void RemoveAllDeliveredNotifications()
		{
		}
	}
}
