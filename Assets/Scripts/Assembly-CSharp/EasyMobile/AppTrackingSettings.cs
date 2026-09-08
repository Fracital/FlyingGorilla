using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AppTrackingSettings : IIOSInfoItemRequired
	{
		[SerializeField]
		private List<iOSInfoPlistItem> mIOSInfoPlistKeys;

		public List<iOSInfoPlistItem> GetIOSInfoPlistKeys()
		{
			return null;
		}
	}
}
