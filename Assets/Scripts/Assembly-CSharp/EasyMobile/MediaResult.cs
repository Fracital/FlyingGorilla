using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class MediaResult
	{
		internal string contentUri;

		internal string absoluteUri;

		private int loadedImageSize;

		private Texture2D loadedImage;

		public MediaType Type { get; private set; }

		public string Uri => null;

		internal MediaResult(MediaType type, string contentUri, string absoluteUri)
		{
		}

		public void LoadImage(Action<string, Texture2D> callback, int maxSize = -1)
		{
		}

		public override string ToString()
		{
			return null;
		}
	}
}
