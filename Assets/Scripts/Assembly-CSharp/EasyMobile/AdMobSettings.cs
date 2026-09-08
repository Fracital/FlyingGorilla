using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AdMobSettings : AdNetworkSettings
	{
		[Serializable]
		public class AdMobTargetingSettings
		{
			[SerializeField]
			private AdChildDirectedTreatment mTagForChildDirectedTreatment;

			[SerializeField]
			private StringStringSerializableDictionary mExtraOptions;

			public AdChildDirectedTreatment TagForChildDirectedTreatment
			{
				get
				{
					return AdChildDirectedTreatment.Unspecified;
				}
				set
				{
				}
			}

			public Dictionary<string, string> ExtraOptions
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

		[SerializeField]
		private AdMobTargetingSettings mTargetingSettings;

		[SerializeField]
		private bool mEnableTestMode;

		[SerializeField]
		private bool mUseAdaptiveBanner;

		[SerializeField]
		private AdId mAppId;

		[SerializeField]
		private AdId mDefaultBannerAdId;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private AdId mDefaultRewardedInterstitialAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomBannerAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedInterstitialAdIds;

		[Obsolete("AppId has been deprecated since Easy Mobile Pro version 2.6.0 because the GoogleMobileAds SDK no longer allows access to this value in runtime.")]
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

		public AdId DefaultRewardedInterstitialAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool EnableTestMode
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool UseAdaptiveBanner
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public AdMobTargetingSettings TargetingSettings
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

		public Dictionary<AdPlacement, AdId> CustomRewardedInterstitialAdIds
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
