using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class SharingSettings : IAndroidPermissionRequired, IIOSInfoItemRequired
	{
		[SerializeField]
		private List<AndroidPermission> mAndroidPermissions;

		[SerializeField]
		private List<iOSInfoPlistItem> mIOSInfoPlistItems;

		public List<AndroidPermission> GetAndroidPermissions()
		{
			return null;
		}

		public List<iOSInfoPlistItem> GetIOSInfoPlistKeys()
		{
			return null;
		}
	}
}
