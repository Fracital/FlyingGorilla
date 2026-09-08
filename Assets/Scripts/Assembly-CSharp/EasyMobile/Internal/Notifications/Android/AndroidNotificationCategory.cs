using System;

namespace EasyMobile.Internal.Notifications.Android
{
	[Serializable]
	internal class AndroidNotificationCategory
	{
		[Serializable]
		internal class AndroidActionButton
		{
			public string id;

			public string title;

			public string icon;
		}

		public string id;

		public string groupId;

		public string name;

		public string description;

		public int importance;

		public bool enableBadge;

		public int lights;

		public int lightColor;

		public int vibration;

		public int[] vibrationPattern;

		public int lockScreenVisibility;

		public int sound;

		public string soundName;

		public AndroidActionButton[] actionButtons;

		internal string ToJson()
		{
			return null;
		}

		internal static AndroidNotificationCategory FromCrossPlatformCategory(NotificationCategory category)
		{
			return null;
		}
	}
}
