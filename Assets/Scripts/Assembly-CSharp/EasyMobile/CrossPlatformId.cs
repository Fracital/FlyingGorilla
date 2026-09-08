using System;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class CrossPlatformId
	{
		[SerializeField]
		[Rename("iOS ID")]
		protected string mIosId;

		[SerializeField]
		[Rename("Android ID")]
		protected string mAndroidId;

		public virtual string Id => null;

		public virtual string IosId => null;

		public virtual string AndroidId => null;

		public CrossPlatformId(string iOSId, string androidId)
		{
		}

		public override string ToString()
		{
			return null;
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		public static bool operator ==(CrossPlatformId a, CrossPlatformId b)
		{
			return false;
		}

		public static bool operator !=(CrossPlatformId a, CrossPlatformId b)
		{
			return false;
		}
	}
}
