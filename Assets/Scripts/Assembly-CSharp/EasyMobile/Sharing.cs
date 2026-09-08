using EasyMobile.Internal.Sharing;
using UnityEngine;

namespace EasyMobile
{
	public static class Sharing
	{
		private static ISharingClient sSharingClient;

		private static ISharingClient SharingClient => null;

		public static void ShareText(string text, string subject = "")
		{
		}

		public static void ShareURL(string url, string subject = "")
		{
		}

		public static void ShareImage(string imagePath, string message, string subject = "")
		{
		}

		public static string ShareScreenshot(string filename, string message, string subject = "")
		{
			return null;
		}

		public static string ShareScreenshot(float startX, float startY, float width, float height, string filename, string message, string subject = "")
		{
			return null;
		}

		public static string ShareTexture2D(Texture2D tt, string filename, string message, string subject = "")
		{
			return null;
		}

		public static string SaveScreenshot(string filename)
		{
			return null;
		}

		public static string SaveScreenshot(float startX, float startY, float width, float height, string filename)
		{
			return null;
		}

		public static Texture2D CaptureScreenshot()
		{
			return null;
		}

		public static Texture2D CaptureScreenshot(float startX, float startY, float width, float height)
		{
			return null;
		}

		private static ISharingClient GetSharingClient()
		{
			return null;
		}
	}
}
