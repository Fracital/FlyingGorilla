using System;
using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidDeviceGallery : IDeviceGallery
	{
		private const string NativeClassName = "com.sglib.easymobile.androidnative.media.DeviceGallery";

		private const string NativeSaveImageName = "saveImage";

		private const string NativePickName = "pick";

		private const string NativeLoadImageContentUri = "loadImageFromContentUri";

		private const string NativeLoadImageAbsoluteUri = "loadImageFromAbsoluteUri";

		private const string NullNativeGalleryMessage = "Couldn't create Gallery native wrapper class.";

		private const string NullImageMessage = "Can't save a null image.";

		private const string NullCallbackMessage = "This method won't run because the callback is null.";

		private AndroidJavaObject nativeGallery;

		public void Pick(Action<string, MediaResult[]> callback)
		{
		}

		public void SaveImage(Texture2D image, string name, ImageFormat format = ImageFormat.JPG, Action<string> callback = null)
		{
		}

		public void SaveImage(Texture2D image, string name, string androidAlbumName, ImageFormat format = ImageFormat.JPG, Action<string> callback = null)
		{
		}

		public void LoadImage(MediaResult media, Action<string, Texture2D> callback, int maxSize = -1)
		{
		}

		internal void LoadImageFromContentUri(string uri, Action<string, Texture2D> callback, int maxSize = -1)
		{
		}

		internal void LoadImageFromAbsoluteUri(string uri, Action<string, Texture2D> callback, int maxSize = -1)
		{
		}
	}
}
