using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasyMobile
{
	public static class RuntimeManager
	{
		private const string APP_INSTALLATION_TIMESTAMP_PPKEY = "EM_APP_INSTALLATION_TIMESTAMP";

		private static bool mIsInitialized;

		[CompilerGenerated]
		private static Action m_Initialized;

		public static event Action Initialized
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

		public static void Init()
		{
		}

		public static bool IsInitialized()
		{
			return false;
		}

		public static DateTime GetAppInstallationTimestamp()
		{
			return default;
		}

		public static void EnableUnityDebugLog(bool isEnabled)
		{
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void AutoInitialize()
		{
		}

		private static void Configure(GameObject go)
		{
		}
	}
}
