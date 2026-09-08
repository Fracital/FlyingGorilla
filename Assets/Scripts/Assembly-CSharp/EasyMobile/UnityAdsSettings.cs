using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class UnityAdsSettings : AdNetworkSettings
	{
		public const string DEFAULT_INTERSTITIAL_ID_ANDROID = "Interstitial_Android";

		public const string DEFAULT_INTERSTITIAL_ID_IOS = "Interstitial_iOS";

		public const string DEFAULT_REWARDED_ID_ANDROID = "Rewarded_Android";

		public const string DEFAULT_REWARDED_ID_IOS = "Rewarded_iOS";

		public const string DEFAULT_BANNER_ID_ANDROID = "Banner_Android";

		public const string DEFAULT_BANNER_ID_IOS = "Banner_iOS";

		[SerializeField]
		private AdId mAppId;

		[SerializeField]
		private AdId mDefaultBannerAdId;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomBannerAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		[SerializeField]
		private bool mEnableTestMode;

		[SerializeField]
		private bool mUseUnityAd4Client;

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

		public bool UseUnityAd4Client
		{
			get
			{
				return false;
			}
			set
			{
			}
		}
	}
}
