using System.Collections.Generic;

namespace EasyMobile
{
	public class ChartboostClientImpl : AdClientImpl
	{
		private const string NO_SDK_MESSAGE = "SDK missing. Please import the Chartboost plugin.";

		private const string BANNER_UNSUPPORTED_MESSAGE = "Chartboost does not support banner ad format.";

		private static ChartboostClientImpl sInstance;

		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_Chartboost_DataPrivacyConsent";

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		public override bool IsSdkAvail => false;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override string NoSdkMessage => null;

		protected override string DataPrivacyConsentSaveKey => null;

		private ChartboostClientImpl()
		{
		}

		public static ChartboostClientImpl CreateClient()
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

		protected override void InternalShowBannerAd(AdPlacement _, BannerAdPosition __, BannerAdSize ___)
		{
		}

		protected override void InternalHideBannerAd(AdPlacement _)
		{
		}

		protected override void InternalDestroyBannerAd(AdPlacement _)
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
