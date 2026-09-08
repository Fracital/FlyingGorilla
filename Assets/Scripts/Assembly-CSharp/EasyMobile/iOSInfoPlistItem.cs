using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class iOSInfoPlistItem
	{
		public const string NSPhotoLibraryUsageDescription = "NSPhotoLibraryUsageDescription";

		public const string NSPhotoLibraryAddUsageDescription = "NSPhotoLibraryAddUsageDescription";

		public const string NSCameraUsageDescription = "NSCameraUsageDescription";

		public const string NSMicrophoneUsageDescription = "NSMicrophoneUsageDescription";

		public const string NSContactsUsageDescription = "NSContactsUsageDescription";

		public const string NSUserTrackingUsageDescription = "NSUserTrackingUsageDescription";

		public const string DefaultUsageDescription = "[Your usage description]";

		[SerializeField]
		private string mKey;

		[SerializeField]
		private string mValue;

		public string Key => null;

		public string Value
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public iOSInfoPlistItem(string key, string value)
		{
		}

		public iOSInfoPlistItem(string key)
		{
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		public override string ToString()
		{
			return null;
		}
	}
}
