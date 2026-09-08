using System;

namespace EasyMobile.Internal.Notifications
{
	internal class AndroidLocalNotificationClient : ILocalNotificationClient
	{
		private bool mIsInitialized;

		private NotificationsSettings mSettings;

		public void Init(NotificationsSettings settings, INotificationListener listener)
		{
		}

		public bool IsInitialized()
		{
			return false;
		}

		public void ScheduleLocalNotification(string id, DateTime fireDate, NotificationContent content)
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
