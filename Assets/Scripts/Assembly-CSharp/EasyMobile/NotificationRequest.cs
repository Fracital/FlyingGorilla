using System;

namespace EasyMobile
{
	public class NotificationRequest
	{
		public string id;

		public NotificationContent content;

		public DateTime nextTriggerDate;

		public NotificationRepeat repeat;

		public NotificationRequest(string id, NotificationContent content, DateTime nextTriggerDate, NotificationRepeat repeat)
		{
		}
	}
}
