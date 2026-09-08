using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidMediaResultBridge
	{
		private const string NativeTypeName = "getType";

		private const string NativeContentUriName = "getContentUri";

		private const string NativeAbsoluteUriName = "getAbsoluteUri";

		private AndroidJavaObject nativeObject;

		public MediaType Type => MediaType.None;

		public string ContentUri => null;

		public string AbsoluteUri => null;

		public AndroidMediaResultBridge(AndroidJavaObject nativeObject)
		{
		}

		public static explicit operator MediaResult(AndroidMediaResultBridge result)
		{
			return null;
		}
	}
}
