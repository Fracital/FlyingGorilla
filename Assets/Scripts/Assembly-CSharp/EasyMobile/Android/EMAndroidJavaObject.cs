using System;
using UnityEngine;

namespace EasyMobile.Android
{
	internal class EMAndroidJavaObject : IDisposable
	{
		private readonly AndroidJavaObject nativeObj;

		public AndroidJavaObject NativeObject => null;

		public EMAndroidJavaObject(string className, params object[] args)
		{
		}

		public EMAndroidJavaObject(AndroidJavaObject nativeObj)
		{
		}

		public void Dispose()
		{
		}

		public void Call(string methodName, params object[] args)
		{
		}

		public T Call<T>(string methodName, params object[] args)
		{
			return default;
		}

		public void CallStatic(string methodName, params object[] args)
		{
		}

		public T CallStatic<T>(string methodName, params object[] args)
		{
			return default;
		}

		public T Get<T>(string fieldName)
		{
			return default;
		}

		public T GetStatic<T>(string fieldName)
		{
			return default;
		}

		public void Set<T>(string fieldName, T val)
		{
		}

		public void SetStatic<T>(string fieldName, T val)
		{
		}

		public IntPtr GetRawObject()
		{
			return (IntPtr)0;
		}

		public IntPtr GetRawClass()
		{
			return (IntPtr)0;
		}
	}
}
