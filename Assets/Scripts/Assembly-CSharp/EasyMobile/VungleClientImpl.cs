using System.Collections.Generic;
using UnityEngine;

namespace EasyMobile
{
	public class VungleClientImpl : AdClientImpl
	{
		private class AppStateHandler : MonoBehaviour
		{
			private static AppStateHandler instance;

			private void Awake()
			{
			}
		}

		private class VungleAd
		{
			public readonly AdId Id;

			public readonly AdPlacement Placement;

			public VungleAd(AdId id, AdPlacement placement)
			{
			}
		}

		private class VungleBannerAd : VungleAd
		{
			private bool isShowing;

			public VungleBannerAd(AdId id, AdPlacement placement)
				: base(id, placement)
			{
			}

			internal void Destroy()
			{
			}

			internal void Hide()
			{
			}

			internal void Show(BannerAdSize size, BannerAdPosition position)
			{
			}

			public void BannerLoadedShowIfRequired()
			{
			}
		}

		private class VungleInterstitialAd : VungleAd
		{
			public VungleInterstitialAd(AdId id, AdPlacement placement, Dictionary<string, object> options)
				: base(id, placement)
			{
			}

			public void Load()
			{
			}

			internal void Show()
			{
			}

			internal bool IsReady()
			{
				return false;
			}
		}

		private class VungleRewardedAd : VungleAd
		{
			public VungleRewardedAd(AdId id, AdPlacement placement, Dictionary<string, object> options)
				: base(id, placement)
			{
			}

			public void Load()
			{
			}

			internal void Show()
			{
			}

			internal bool IsReady()
			{
				return false;
			}
		}

		private static VungleClientImpl sInstance;

		private const string NO_SDK_MESSAGE = "SDK missing. Please import the Vungle plugin.";

		private VungleSettings mAdSettings;

		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_Vungle_DataPrivacyConsent";

		private Dictionary<AdPlacement, VungleBannerAd> customBannerPlacementDict;

		private Dictionary<AdPlacement, VungleRewardedAd> customRewardedPlacementDict;

		private Dictionary<AdPlacement, VungleInterstitialAd> customInterstitialPlacementDict;

		private VungleInterstitialAd defaultInterstitial;

		private VungleRewardedAd defaultRewarded;

		private VungleBannerAd defaultBanner;

		private Dictionary<string, object> options;

		public override bool IsSdkAvail => false;

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		protected override string NoSdkMessage => null;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override string DataPrivacyConsentSaveKey => null;

		public static VungleClientImpl CreateClient()
		{
			return null;
		}

		protected override void InternalInit()
		{
		}

		private VungleBannerAd GetBannerVungleAd(AdPlacement placement)
		{
			return null;
		}

		private VungleInterstitialAd GetInterstitialVungleAd(AdPlacement placement)
		{
			return null;
		}

		private VungleRewardedAd GetRewardedVungleAd(AdPlacement placement)
		{
			return null;
		}

		private VungleAd FindVungleAd(string id)
		{
			return null;
		}

		public override bool IsValidPlacement(AdPlacement placement, AdType type)
		{
			return false;
		}

		protected override void ApplyDataPrivacyConsent(ConsentStatus consent)
		{
		}

		protected override void InternalDestroyBannerAd(AdPlacement placement)
		{
		}

		protected override void InternalHideBannerAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override bool InternalIsRewardedAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override void InternalLoadInterstitialAd(AdPlacement placement)
		{
		}

		protected override void InternalLoadRewardedAd(AdPlacement placement)
		{
		}

		protected override void InternalShowBannerAd(AdPlacement placement, BannerAdPosition position, BannerAdSize size)
		{
		}

		protected override void InternalShowInterstitialAd(AdPlacement placement)
		{
		}

		protected override void InternalShowRewardedAd(AdPlacement placement)
		{
		}
	}
}
