using System;

namespace EasyMobile.Internal.Notifications.Android
{
	[Serializable]
	internal class AndroidNotificationRequest
	{
		public string id;

		public string title;

		public string message;

		public string userInfo;

		public string categoryId;

		public string smallIcon;

		public string largeIcon;

		public long fireTimeMillis;

		public long repeatSecs;

		public int requestCode;

		internal AndroidNotificationRequest(string id, string title, string message, string infoJson, string categoryId, string smallIcon, string largeIcon, long fireTimeMillis, long repeatSecs, int requestCode)
		{
		}

		internal NotificationRequest ToCrossPlatformNotificationRequest()
		{
			return null;
		}

		internal static AndroidNotificationRequest FromJson(string jsonData)
		{
			return null;
		}
	}
}
