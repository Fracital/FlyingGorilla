using System;
using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidMediaCollectedProxy : AndroidJavaProxy
	{
		private const string NativeListenerName = "com.sglib.easymobile.androidnative.media.listeners.IMediaCollectedListener";

		private Action<string, MediaResult> callback;

		public AndroidMediaCollectedProxy(Action<string, MediaResult> callback)
			: base((string)null)
		{
		}

		public void OnNativeCallback(string error, AndroidJavaObject result)
		{
		}

		public override AndroidJavaObject Invoke(string methodName, object[] args)
		{
			return null;
		}
	}
}
