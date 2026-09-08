using System;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class IronSourceSettings : AdNetworkSettings
	{
		[Serializable]
		public class SegmentSettings
		{
			public int age;

			public string gender;

			public int level;

			public bool isPaying;

			public long userCreationDate;

			public double iapt;

			public string segmentName;

			public StringStringSerializableDictionary customParams;
		}

		public enum IronSourceBannerType
		{
			Banner = 0,
			LargeBanner = 1,
			RectangleBanner = 2,
			SmartBanner = 3
		}

		[SerializeField]
		private AdId mAppId;

		[SerializeField]
		private bool mUseAdvancedSetting;

		[SerializeField]
		private SegmentSettings mSegments;

		public AdId AppId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool UseAdvancedSetting
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public SegmentSettings Segments
		{
			get
			{
				return null;
			}
			set
			{
			}
		}
	}
}
