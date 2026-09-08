using System;
using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidSaveImageProxy : AndroidJavaProxy
	{
		private const string NativeListenerName = "com.sglib.easymobile.androidnative.media.listeners.ISaveImageListener";

		private Action<string> callback;

		public AndroidSaveImageProxy(Action<string> callback)
			: base((string)null)
		{
		}

		public void OnNativeCallback(string error)
		{
		}

		public override AndroidJavaObject Invoke(string methodName, object[] args)
		{
			return null;
		}
	}
}
