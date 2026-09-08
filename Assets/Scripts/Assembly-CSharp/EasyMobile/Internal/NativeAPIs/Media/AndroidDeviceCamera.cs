using System;
using UnityEngine;

namespace EasyMobile.Internal.NativeAPIs.Media
{
	internal class AndroidDeviceCamera : IDeviceCamera
	{
		private const string NativeClassName = "com.sglib.easymobile.androidnative.media.DeviceCamera";

		private const string NativeIsCameraAvailableName = "isCameraAvailable";

		private const string NativeTakePicktureName = "takePicture";

		private const string NativeRecordVideoName = "recordVideo";

		private const string CantCreateNativeCameraMessage = "The native camera object coundn't be initialized.";

		private const string CameraUnsupportedDeviceMessage = " camera is not supported on this device.";

		private AndroidJavaObject NativeCamera;

		public bool IsCameraAvailable(CameraType cameraType)
		{
			return false;
		}

		public void TakePicture(CameraType cameraType, Action<string, MediaResult> callback)
		{
		}

		public void RecordVideo(CameraType cameraType, Action<string, MediaResult> callback)
		{
		}
	}
}
