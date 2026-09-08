using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AudienceNetworkSettings : AdNetworkSettings
	{
		public enum FBAudienceBannerAdSize
		{
			_50 = 0,
			_90 = 1,
			_250 = 2
		}

		[SerializeField]
		private FBAudienceBannerAdSize mBannerAdSize;

		[SerializeField]
		private bool mEnableTestMode;

		[SerializeField]
		private string[] mTestDevices;

		[SerializeField]
		private AdId mDefaultBannerId;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomBannerIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		public FBAudienceBannerAdSize BannerAdSize
		{
			get
			{
				return FBAudienceBannerAdSize._50;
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

		public string[] TestDevices
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdId DefaultBannerId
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

		public Dictionary<AdPlacement, AdId> CustomBannerIds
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
