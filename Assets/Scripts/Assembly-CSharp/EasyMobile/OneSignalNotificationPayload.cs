using System.Collections.Generic;

namespace EasyMobile
{
	public class OneSignalNotificationPayload
	{
		public string notificationID;

		public string sound;

		public string title;

		public string body;

		public string subtitle;

		public string launchURL;

		public Dictionary<string, object> additionalData;

		public Dictionary<string, object> actionButtons;

		public bool contentAvailable;

		public int badge;

		public string smallIcon;

		public string largeIcon;

		public string bigPicture;

		public string smallIconAccentColor;

		public string ledColor;

		public int lockScreenVisibility;

		public string groupKey;

		public string groupMessage;

		public string fromProjectNumber;

		public static OneSignalNotificationPayload FromJSONDict(string id, Dictionary<string, object> jsonDict)
		{
			return null;
		}

		internal NotificationContent ToNotificationContent()
		{
			return null;
		}
	}
}
