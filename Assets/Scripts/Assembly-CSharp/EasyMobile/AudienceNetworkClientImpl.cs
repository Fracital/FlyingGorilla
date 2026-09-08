using System.Collections.Generic;

namespace EasyMobile
{
	public class AudienceNetworkClientImpl : AdClientImpl
	{
		private const string NO_SDK_MESSAGE = "SDK missing. Please import the FB Audience Network plugin.";

		private const string AD_HANDLER_GO_NAME = "EM_Ads_FBAN_Handler";

		private static AudienceNetworkClientImpl sInstance;

		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_FacebookAudience_DataPrivacyConsent";

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		public override bool IsSdkAvail => false;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override string NoSdkMessage => null;

		protected override string DataPrivacyConsentSaveKey => null;

		private AudienceNetworkClientImpl()
		{
		}

		public static AudienceNetworkClientImpl CreateClient()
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

		protected override void ApplyDataPrivacyConsent(ConsentStatus consent)
		{
		}

		protected virtual void SetupTestMode(AudienceNetworkSettings adSettings)
		{
		}

		protected virtual void SetupTestDevices(string[] ids)
		{
		}
	}
}
