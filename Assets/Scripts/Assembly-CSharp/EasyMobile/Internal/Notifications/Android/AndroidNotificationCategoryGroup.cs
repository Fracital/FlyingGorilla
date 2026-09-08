using System;

namespace EasyMobile.Internal.Notifications.Android
{
	[Serializable]
	internal class AndroidNotificationCategoryGroup
	{
		public string id;

		public string name;

		internal string ToJson()
		{
			return null;
		}

		internal static AndroidNotificationCategoryGroup FromCrossPlatformCategoryGroup(NotificationCategoryGroup categoryGroup)
		{
			return null;
		}
	}
}
