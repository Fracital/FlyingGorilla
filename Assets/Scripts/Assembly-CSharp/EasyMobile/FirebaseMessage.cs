using System;
using System.Collections.Generic;
using Firebase.Messaging;

namespace EasyMobile
{
	public class FirebaseMessage
	{
		public string Error { get; private set; }

		public string Priority { get; private set; }

		public string MessageType { get; private set; }

		public string MessageId { get; set; }

		public byte[] RawData { get; private set; }

		public IDictionary<string, string> Data { get; set; }

		public string CollapseKey { get; private set; }

		public string To { get; set; }

		public string From { get; private set; }

		public Uri Link { get; private set; }

		public FirebaseNotification Notification { get; private set; }

		public TimeSpan TimeToLive { get; private set; }

		public string ErrorDescription { get; private set; }

		public bool NotificationOpened { get; private set; }

		internal FirebaseMessage(Firebase.Messaging.FirebaseMessage firebaseMessage)
		{
		}

		public NotificationContent ToNotificationContent()
		{
			return null;
		}

		public int GetNotificationContentBadge()
		{
			return 0;
		}
	}
}
