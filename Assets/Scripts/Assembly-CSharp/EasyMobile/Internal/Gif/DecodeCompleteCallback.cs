using UnityEngine;

namespace EasyMobile.Internal.Gif
{
	internal delegate void DecodeCompleteCallback(int taskId, GifMetadata gifMetadata, GifFrameMetadata[] gifFrameMetadata, Color32[][] imageData);
}
