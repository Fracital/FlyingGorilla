using System;

namespace EasyMobile.Internal
{
	internal static class PInvokeCallbackUtil
	{
		internal enum Type
		{
			Permanent = 0,
			Temporary = 1
		}

		private static readonly bool VERBOSE_DEBUG;

		internal static IntPtr ToIntPtr<T>(Action<T> callback, Func<IntPtr, T> conversionFunction) where T : InteropObject
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr<T, P>(Action<T, P> callback, Func<IntPtr, T> conversionFunction) where T : InteropObject
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr<T, P>(Action<T, P> callback, Func<IntPtr, T> conversionFunctionT, Func<IntPtr, P> conversionFunctionP) where T : InteropObject where P : InteropObject
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr<T, P>(Action<T, P> callback)
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr<T>(Action<T> callback)
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr(Action callback)
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr<T, P>(Func<T, P> function)
		{
			return (IntPtr)0;
		}

		internal static IntPtr ToIntPtr(Delegate callback)
		{
			return (IntPtr)0;
		}

		internal static T IntPtrToTempCallback<T>(IntPtr handle) where T : class
		{
			return null;
		}

		internal static T IntPtrToPermanentCallback<T>(IntPtr handle) where T : class
		{
			return null;
		}

		internal static void UnpinCallbackHandle(IntPtr handle)
		{
		}

		private static T IntPtrToCallback<T>(IntPtr handle, bool unpinHandle) where T : class
		{
			return null;
		}

		internal static void PerformInternalCallback(string callbackName, Type callbackType, IntPtr callbackPtr)
		{
		}

		internal static void PerformInternalCallback<T>(string callbackName, Type callbackType, T param, IntPtr callbackPtr)
		{
		}

		internal static void PerformInternalCallback<T, P>(string callbackName, Type callbackType, T param1, P param2, IntPtr callbackPtr)
		{
		}

		internal static P PerformInternalFunction<T, P>(string funcName, Type callbackType, T param, IntPtr funcPtr)
		{
			return default;
		}

		private static void InvokeConvertedCallback(string callbackName, Action callback)
		{
		}

		private static void InvokeConvertedCallback<T>(string callbackName, Action<T> callback, T param)
		{
		}

		private static void InvokeConvertedCallback<T, P>(string callbackName, Action<T, P> callback, T param1, P param2)
		{
		}

		private static P InvokeConvertedFunction<T, P>(string funcName, Func<T, P> function, T param)
		{
			return default;
		}
	}
}
