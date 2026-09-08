using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AppLovinSettings : AdNetworkSettings
	{
		[SerializeField]
		private bool mAgeRestrictMode;

		[SerializeField]
		private string mSDKKey;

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

		public string SDKKey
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

		public bool AgeRestrictMode
		{
			get
			{
				return false;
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
	}
}
