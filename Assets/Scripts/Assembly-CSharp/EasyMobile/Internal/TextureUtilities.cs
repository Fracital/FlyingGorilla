using System.Threading;
using UnityEngine;

namespace EasyMobile.Internal
{
	internal static class TextureUtilities
	{
		public class ThreadData
		{
			public int start;

			public int end;

			public ThreadData(int s, int e)
			{
			}
		}

		private static Color[] texColors;

		private static Color[] newColors;

		private static int oldWidth;

		private static float ratioX;

		private static float ratioY;

		private static int newWidth;

		private static int finishCount;

		private static Mutex mutex;

		public static Texture2D Decode(string encodedImage)
		{
			return null;
		}

		public static Texture2D Decode(byte[] bytes)
		{
			return null;
		}

		public static string Encode(Texture2D texture, ImageFormat format = ImageFormat.PNG)
		{
			return null;
		}

		public static byte[] EncodeAsByteArray(Texture2D texture, ImageFormat format = ImageFormat.PNG)
		{
			return null;
		}

		public static void PointScale(this Texture2D texture, int newWidth, int newHeight)
		{
		}

		public static void BilinearScale(this Texture2D texture, int newWidth, int newHeight)
		{
		}

		private static void ThreadedScale(Texture2D tex, int newWidth, int newHeight, bool useBilinear)
		{
		}

		private static void BilinearScale(object obj)
		{
		}

		private static void PointScale(object obj)
		{
		}

		private static Color ColorLerpUnclamped(Color c1, Color c2, float value)
		{
			return default;
		}
	}
}
