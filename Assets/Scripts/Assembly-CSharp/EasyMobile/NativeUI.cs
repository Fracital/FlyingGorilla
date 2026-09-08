using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasyMobile
{
	public static class NativeUI
	{
		public enum UserInterfaceStyle
		{
			Unspecified = 0,
			Light = 1,
			Dark = 2
		}

		[AddComponentMenu(null)]
		public class AlertPopup : MonoBehaviour
		{
			[CompilerGenerated]
			private Action<int> m_OnComplete;

			private static readonly string ALERT_GAMEOBJECT;

			public static AlertPopup Instance { get; private set; }

			public event Action<int> OnComplete
			{
				[CompilerGenerated]
				add
				{
				}
				[CompilerGenerated]
				remove
				{
				}
			}

			internal static AlertPopup ShowThreeButtonAlert(string title, string message, string button1, string button2, string button3)
			{
				return null;
			}

			internal static AlertPopup ShowTwoButtonAlert(string title, string message, string button1, string button2)
			{
				return null;
			}

			internal static AlertPopup ShowOneButtonAlert(string title, string message, string button)
			{
				return null;
			}

			internal static AlertPopup Alert(string title, string message)
			{
				return null;
			}

			internal static void ShowToast(string message, bool isLongToast = false)
			{
			}

			private void OnNativeAlertCallback(string buttonIndex)
			{
			}
		}

		public static AlertPopup ShowThreeButtonAlert(string title, string message, string button1, string button2, string button3)
		{
			return null;
		}

		public static AlertPopup ShowTwoButtonAlert(string title, string message, string button1, string button2)
		{
			return null;
		}

		public static AlertPopup Alert(string title, string message, string button)
		{
			return null;
		}

		public static AlertPopup Alert(string title, string message)
		{
			return null;
		}

		public static bool IsShowingAlert()
		{
			return false;
		}

		public static void ShowToast(string message, bool isLongToast = false)
		{
		}

		public static UserInterfaceStyle GetCurrentIOSUserInterfaceStyle()
		{
			return UserInterfaceStyle.Unspecified;
		}
	}
}
