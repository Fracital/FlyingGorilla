using System;

namespace EasyMobile.Internal.Notifications.Android
{
	internal static class AndroidNotificationNative
	{
		private const string ANDROID_JAVA_CLASS = "com.sglib.easymobile.androidnative.notification.NotificationUnityInterface";

		internal static void _InitNativeClient(string categoryGroupsJson, string categoriesJson, string listenerName, string backgroundNotificationMethodName, string foregroundNotificationMethodName)
		{
		}

		internal static void _ScheduleLocalNotification(string id, long delaySecs, long repeatSecs, string title, string body, string userInfoJson, string categoryId, string smallIcon, string largeIcon)
		{
		}

		internal static void _GetPendingLocalNotifications(Action<AndroidNotificationRequest[]> callback)
		{
		}

		internal static void _CancelPendingLocalNotificationRequest(string id)
		{
		}

		internal static void _CancelAllPendingLocalNotificationRequests()
		{
		}

		internal static void _CancelAllShownNotifications()
		{
		}
	}
}
