using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AdSettings
	{
		[Serializable]
		public struct DefaultAdNetworks
		{
			public BannerAdNetwork bannerAdNetwork;

			public InterstitialAdNetwork interstitialAdNetwork;

			public RewardedAdNetwork rewardedAdNetwork;

			public RewardedInterstitialAdNetwork rewardedInterstitialNetwork;

			public DefaultAdNetworks(BannerAdNetwork banner, InterstitialAdNetwork interstitial, RewardedAdNetwork rewarded, RewardedInterstitialAdNetwork rewardedInterstitial)
			{
				bannerAdNetwork = BannerAdNetwork.None;
				interstitialAdNetwork = InterstitialAdNetwork.None;
				rewardedAdNetwork = RewardedAdNetwork.None;
				rewardedInterstitialNetwork = RewardedInterstitialAdNetwork.None;
			}
		}

		[SerializeField]
		private bool mAutoInit;

		[SerializeField]
		private AutoAdLoadingMode mAutoLoadAdsMode;

		[SerializeField]
		[Range(5f, 100f)]
		private float mAdCheckingInterval;

		[SerializeField]
		[Range(5f, 100f)]
		private float mAdLoadingInterval;

		[SerializeField]
		private DefaultAdNetworks mIosDefaultAdNetworks;

		[SerializeField]
		private DefaultAdNetworks mAndroidDefaultAdNetworks;

		[SerializeField]
		private AdColonySettings mAdColony;

		[SerializeField]
		private AdMobSettings mAdMob;

		[SerializeField]
		private AppLovinSettings mAppLovin;

		[SerializeField]
		private AudienceNetworkSettings mFBAudience;

		[SerializeField]
		private ChartboostSettings mChartboost;

		[SerializeField]
		private FairBidSettings mFairBid;

		[SerializeField]
		private IronSourceSettings mIronSource;

		[SerializeField]
		private MoPubSettings mMoPub;

		[SerializeField]
		private TapjoySettings mTapjoy;

		[SerializeField]
		private UnityAdsSettings mUnityAds;

		[SerializeField]
		private VungleSettings mVungleAds;

		public bool AutoInit
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public AutoAdLoadingMode AutoAdLoadingMode
		{
			get
			{
				return AutoAdLoadingMode.None;
			}
			set
			{
			}
		}

		public float AdCheckingInterval
		{
			get
			{
				return 0f;
			}
			set
			{
			}
		}

		public float AdLoadingInterval
		{
			get
			{
				return 0f;
			}
			set
			{
			}
		}

		public DefaultAdNetworks IosDefaultAdNetworks => default;

		public DefaultAdNetworks AndroidDefaultAdNetworks => default;

		public AdColonySettings AdColony => null;

		public AdMobSettings AdMob => null;

		public AppLovinSettings AppLovin => null;

		public AudienceNetworkSettings AudienceNetwork => null;

		public ChartboostSettings Chartboost => null;

		public FairBidSettings FairBid => null;

		public IronSourceSettings IronSource => null;

		public MoPubSettings MoPub => null;

		public TapjoySettings Tapjoy => null;

		public UnityAdsSettings UnityAds => null;

		public VungleSettings VungleAds => null;
	}
}
