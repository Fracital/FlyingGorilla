namespace EasyMobile.Internal.Sharing
{
	internal class AndroidSharingClient : ISharingClient
	{
		private const string NATIVE_SHARING_CLASS = "com.sglib.easymobile.androidnative.sharing.Sharing";

		private const string NATIVE_SHARE_TEXT_OR_URL_METHOD = "shareTextOrURL";

		private const string NATIVE_SHARE_IMAGE_METHOD = "shareImage";

		public void ShareImage(string imagePath, string message, string subject = "")
		{
		}

		public void ShareText(string text, string subject = "")
		{
		}

		public void ShareURL(string url, string subject = "")
		{
		}
	}
}
