using System;
using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidLoadImageProxy : AndroidJavaProxy
	{
		private const string NativeListenerName = "com.sglib.easymobile.androidnative.media.listeners.ILoadImageListener";

		private Action<string, Texture2D> callback;

		public AndroidLoadImageProxy(Action<string, Texture2D> callback)
			: base((string)null)
		{
		}

		public void OnNativeCallback(string error, byte[] data)
		{
		}

		public override AndroidJavaObject Invoke(string methodName, AndroidJavaObject[] javaArgs)
		{
			return null;
		}
	}
}
