using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile.Internal
{
	[AddComponentMenu(null)]
	internal class RuntimeHelper : MonoBehaviour
	{
		private static RuntimeHelper mInstance;

		private static List<Action> mToMainThreadQueue;

		private List<Action> localToMainThreadQueue;

		private static bool mIsToMainThreadQueueEmpty;

		private static List<Action<bool>> mPauseCallbackQueue;

		private static List<Action<bool>> mFocusCallbackQueue;

		private static bool mIsDummy;

		public static RuntimeHelper Instance => null;

		public static void Init()
		{
		}

		public static void InitIfNeeded()
		{
		}

		public static bool IsInitialized()
		{
			return false;
		}

		public static DateTime GetAppInstallationTime()
		{
			return default;
		}

		public static Coroutine RunCoroutine(IEnumerator routine)
		{
			return null;
		}

		public static void EndCoroutine(IEnumerator routine)
		{
		}

		public static Action ToMainThread(Action act)
		{
			return null;
		}

		public static Action<T> ToMainThread<T>(Action<T> act)
		{
			return null;
		}

		public static Action<T1, T2> ToMainThread<T1, T2>(Action<T1, T2> act)
		{
			return null;
		}

		public static Action<T1, T2, T3> ToMainThread<T1, T2, T3>(Action<T1, T2, T3> act)
		{
			return null;
		}

		public static void RunOnMainThread(Action action)
		{
		}

		public static void AddFocusCallback(Action<bool> callback)
		{
		}

		public static bool RemoveFocusCallback(Action<bool> callback)
		{
			return false;
		}

		public static void AddPauseCallback(Action<bool> callback)
		{
		}

		public static bool RemovePauseCallback(Action<bool> callback)
		{
			return false;
		}

		public static TKey GetKeyForValue<TKey, TVal>(IDictionary<TKey, TVal> dict, TVal val)
		{
			return default;
		}

		private static void DestroyProxy()
		{
		}

		private void Awake()
		{
		}

		private void OnDisable()
		{
		}

		private void Update()
		{
		}

		private void OnApplicationFocus(bool focused)
		{
		}

		private void OnApplicationPause(bool paused)
		{
		}
	}
}
