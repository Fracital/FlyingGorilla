using System;

namespace EasyMobile.Internal
{
	internal static class InteropObjectFactory<T> where T : InteropObject
	{
		private static StrongToWeakDictionary<IntPtr, T> mBinders;

		public static T FromPointer(IntPtr pointer, Func<IntPtr, T> constructor)
		{
			return null;
		}

		public static T Create(Func<T> constructor, Func<T, IntPtr> ToPointer)
		{
			return null;
		}

		private static T FindExistingBinder(IntPtr pointer)
		{
			return null;
		}

		private static void RegisterNewBinder(IntPtr pointer, T newBinder)
		{
		}
	}
}
