using System.Collections.Generic;

namespace EasyMobile
{
	internal class NoOpClientImpl : AdClientImpl
	{
		private static NoOpClientImpl sInstance;

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		public override bool IsSdkAvail => false;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override string NoSdkMessage => null;

		protected override string DataPrivacyConsentSaveKey => null;

		private NoOpClientImpl()
		{
		}

		public static NoOpClientImpl CreateClient()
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

		protected override void InternalShowBannerAd(AdPlacement placement, BannerAdPosition position, BannerAdSize size)
		{
		}

		protected override void InternalHideBannerAd(AdPlacement placement)
		{
		}

		protected override void InternalDestroyBannerAd(AdPlacement placement)
		{
		}

		protected override void InternalLoadInterstitialAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override void InternalShowInterstitialAd(AdPlacement placement)
		{
		}

		protected override void InternalLoadRewardedAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsRewardedAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override void InternalShowRewardedAd(AdPlacement placement)
		{
		}

		protected override void ApplyDataPrivacyConsent(ConsentStatus consent)
		{
		}
	}
}
