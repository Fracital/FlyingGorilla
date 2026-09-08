using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class VungleSettings : AdNetworkSettings
	{
		[Serializable]
		public class VungleAdvancedSettings
		{
			public enum AdOrientation
			{
				Portrait = 1,
				LandscapeLeft = 2,
				LandscapeRight = 3,
				PortraitUpsideDown = 4,
				Landscape = 5,
				All = 6,
				AllButUpsideDown = 7,
				MatchVideo = 8
			}

			[Serializable]
			public struct PrematureAdClosePopup
			{
				public string alertTitle;

				public string alertText;

				public string closeText;

				public string continueText;
			}

			public AdOrientation adOrientation;

			public PrematureAdClosePopup prematureAdClosePopup;

			public bool enableAdSound;

			public long minimumDiskSpaceForInitialization;

			public long minimumDiskSpaceForAds;

			public bool disableHardwareId;
		}

		[SerializeField]
		private AdId mAppId;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private AdId mDefaultBannerAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomBannerAdIds;

		[SerializeField]
		private bool mUseAdvancedSetting;

		[SerializeField]
		private VungleAdvancedSettings mAdvancedSettings;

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

		public AdId DefaultInterstitialAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdId DefaultRewardedAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdId DefaultBannerAdId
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

		public VungleAdvancedSettings AdvancedSettings
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Dictionary<AdPlacement, AdId> CustomInterstitialAdIds
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Dictionary<AdPlacement, AdId> CustomRewardedAdIds
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Dictionary<AdPlacement, AdId> CustomBannerAdIds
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
