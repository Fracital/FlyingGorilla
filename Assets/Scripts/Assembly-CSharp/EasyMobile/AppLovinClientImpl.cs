using System.Collections.Generic;

namespace EasyMobile
{
	public class AppLovinClientImpl : AdClientImpl
	{
		private class RewardedAdEvents
		{
			private void SubscribeToRewardedEvents()
			{
			}
		}

		private class InterstitialEvents
		{
			private void SubscribeToInterstitialEvents()
			{
			}
		}

		private class BannerEvents
		{
			private void SubscribeToBannerEvents()
			{
			}
		}

		private const string NO_SDK_MESSAGE = "SDK missing. Please import the AppLovin plugin.";

		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_AppLovin_DataPrivacyConsent";

		private static AppLovinClientImpl sInstance;

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		public override bool IsSdkAvail => false;

		protected override string NoSdkMessage => null;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override string DataPrivacyConsentSaveKey => null;

		private AppLovinClientImpl()
		{
		}

		public static AppLovinClientImpl CreateClient()
		{
			return null;
		}

		public override bool IsValidPlacement(AdPlacement placement, AdType type)
		{
			return false;
		}

		protected override void InternalInit()
		{
		}

		protected override void ApplyDataPrivacyConsent(ConsentStatus consent)
		{
		}

		protected override void InternalShowBannerAd(AdPlacement placement, BannerAdPosition position, BannerAdSize size)
		{
		}

		protected override void InternalHideBannerAd(AdPlacement placement)
		{
		}

		protected override void InternalDestroyBannerAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override void InternalLoadInterstitialAd(AdPlacement placement)
		{
		}

		protected override void InternalShowInterstitialAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsRewardedAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override void InternalLoadRewardedAd(AdPlacement placement)
		{
		}

		protected override void InternalShowRewardedAd(AdPlacement placement)
		{
		}
	}
}
