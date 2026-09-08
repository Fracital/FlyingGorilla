using System;
using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidPickFromGalleryProxy : AndroidJavaProxy
	{
		private const string NativeListenerName = "com.sglib.easymobile.androidnative.media.listeners.IPickFromGalleryListener";

		private Action<string, MediaResult[]> callback;

		public AndroidPickFromGalleryProxy(Action<string, MediaResult[]> callback)
			: base((string)null)
		{
		}

		public void OnNativeCallback(string error, AndroidJavaObject[] results)
		{
		}

		public override AndroidJavaObject Invoke(string methodName, AndroidJavaObject[] javaArgs)
		{
			return null;
		}
	}
}
