using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	public class AppLifecycleManager : MonoBehaviour
	{
		private static IAppLifecycleHandler sAppLifecycleHandler;

		public static AppLifecycleManager Instance { get; private set; }

		private void Awake()
		{
		}

		private void OnDestroy()
		{
		}

		private void OnApplicationFocus(bool isFocus)
		{
		}

		private void OnApplicationPause(bool isPaused)
		{
		}

		private void OnApplicationQuit()
		{
		}

		private static IAppLifecycleHandler GetPlatformAppLifecycleHandler()
		{
			return null;
		}
	}
}
