namespace EasyMobile
{
	public static class Media
	{
		private static IDeviceCamera sCameraClient;

		private static IDeviceGallery sGalleryClient;

		public static IDeviceCamera Camera => null;

		public static IDeviceGallery Gallery => null;

		private static IDeviceCamera GetCamera()
		{
			return null;
		}

		private static IDeviceGallery GetGallery()
		{
			return null;
		}
	}
}
