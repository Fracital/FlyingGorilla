using System;

namespace EasyMobile
{
	public interface IDeviceCamera
	{
		bool IsCameraAvailable(CameraType cameraType);

		void TakePicture(CameraType cameraType, Action<string, MediaResult> callback);

		void RecordVideo(CameraType cameraType, Action<string, MediaResult> callback);
	}
}
