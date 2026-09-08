using System;

namespace EasyMobile.Internal.Notifications.Android
{
	[Serializable]
	internal class AndroidNotificationResponse
	{
		public string actionId;

		public AndroidNotificationRequest request;

		internal AndroidNotificationResponse(string actionId, AndroidNotificationRequest request)
		{
		}

		internal static AndroidNotificationResponse FromJson(string jsonData)
		{
			return null;
		}
	}
}
