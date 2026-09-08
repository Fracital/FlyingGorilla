namespace EasyMobile.Internal.Sharing
{
	internal interface ISharingClient
	{
		void ShareText(string text, string subject = "");

		void ShareURL(string url, string subject = "");

		void ShareImage(string imagePath, string message, string subject = "");
	}
}
