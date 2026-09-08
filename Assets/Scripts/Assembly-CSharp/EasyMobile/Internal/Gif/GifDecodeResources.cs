using System.Runtime.InteropServices;

namespace EasyMobile.Internal.Gif
{
	internal class GifDecodeResources
	{
		public GCHandle gifMetadataHandle;

		public GCHandle[] frameMetadataHandles;

		public GCHandle[] imageDataHandles;

		public DecodeCompleteCallback completeCallback;
	}
}
