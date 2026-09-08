using System.Collections.Generic;

namespace EasyMobile
{
	public class IronSourceClientImpl : AdClientImpl
	{
		private const string NO_SDK_MESSAGE = "SDK missing. Please import the ironSource plugin.";

		private static IronSourceClientImpl sInstance;

		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_IronSource_DataPrivacyConsent";

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		public override bool IsSdkAvail => false;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override string NoSdkMessage => null;

		protected override string DataPrivacyConsentSaveKey => null;

		private IronSourceClientImpl()
		{
		}

		public static IronSourceClientImpl CreateClient()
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

		protected override void InternalHideBannerAd(AdPlacement _)
		{
		}

		protected override void InternalDestroyBannerAd(AdPlacement _)
		{
		}

		protected override bool InternalIsInterstitialAdReady(AdPlacement _)
		{
			return false;
		}

		protected override void InternalLoadInterstitialAd(AdPlacement _)
		{
		}

		protected override void InternalShowInterstitialAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsRewardedAdReady(AdPlacement _)
		{
			return false;
		}

		protected override void InternalLoadRewardedAd(AdPlacement _)
		{
		}

		protected override void InternalShowRewardedAd(AdPlacement placement)
		{
		}

		protected override void ApplyDataPrivacyConsent(ConsentStatus consent)
		{
		}

		protected virtual void SetupAdvancedSetting(IronSourceSettings adSettings)
		{
		}

		protected virtual void SetupSegment(IronSourceSettings.SegmentSettings segmentSettings)
		{
		}
	}
}
