using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AndroidPermission
	{
		public const string AndroidPermissionElementName = "uses-permission";

		public const string AndroidFeatureElementName = "uses-feature";

		public const string AndroidPermissionWriteExternalStorage = "android.permission.WRITE_EXTERNAL_STORAGE";

		public const string AndroidPermissionReadContacts = "android.permission.READ_CONTACTS";

		public const string AndroidPermissionWriteContacts = "android.permission.WRITE_CONTACTS";

		public const string AndroidPermissionReceiveBootCompleted = "android.permission.RECEIVE_BOOT_COMPLETED";

		public const string AndroidHardwareCamera = "android.hardware.camera";

		[SerializeField]
		private string mElementName;

		[SerializeField]
		private string mValue;

		public string ElementName
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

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

		public AndroidPermission(string elementName, string value)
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
