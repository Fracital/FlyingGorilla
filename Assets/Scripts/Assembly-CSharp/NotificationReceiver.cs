using EasyMobile;
using UnityEngine;

public class NotificationReceiver : MonoBehaviour
{
	private void Start()
	{
		Notifications.LocalNotificationOpened += OnLocalNotificationOpened;
		Notifications.RemoteNotificationOpened += OnRemoteNotificationOpened;
	}

	private void OnDisable()
	{
		Notifications.LocalNotificationOpened -= OnLocalNotificationOpened;
		Notifications.RemoteNotificationOpened -= OnRemoteNotificationOpened;
	}

	private void OnLocalNotificationOpened(LocalNotification delivered)
	{
		if (!string.IsNullOrEmpty(delivered.actionId))
		{
			Debug.Log("Action ID: " + delivered.actionId);
		}
	}

	private void OnRemoteNotificationOpened(RemoteNotification delivered)
	{
		if (!string.IsNullOrEmpty(delivered.actionId))
		{
			Debug.Log("Action ID: " + delivered.actionId);
		}
	}
}
