using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class ContactsApiSettings : IAndroidPermissionRequired, IIOSInfoItemRequired
	{
		[SerializeField]
		private List<AndroidPermission> mAndroidPermissions;

		[SerializeField]
		private List<iOSInfoPlistItem> mIOSInfoPlistKeys;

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
