using System;
using UnityEngine;

namespace EasyMobile
{
	public interface IDeviceGallery
	{
		void Pick(Action<string, MediaResult[]> callback);

		void SaveImage(Texture2D image, string name, ImageFormat format = ImageFormat.JPG, Action<string> callback = null);

		void SaveImage(Texture2D image, string name, string androidAlbumName, ImageFormat format = ImageFormat.JPG, Action<string> callback = null);

		void LoadImage(MediaResult media, Action<string, Texture2D> callback, int maxSize = -1);
	}
}
