using System;
using System.Collections.Generic;

namespace EasyMobile
{
	public interface IAdClient
	{
		AdNetwork Network { get; }

		bool IsBannerAdSupported { get; }

		bool IsInterstitialAdSupported { get; }

		bool IsRewardedAdSupported { get; }

		bool IsSdkAvail { get; }

		bool IsInitialized { get; }

		List<AdPlacement> DefinedCustomInterstitialAdPlacements { get; }

		List<AdPlacement> DefinedCustomRewardedAdPlacements { get; }

		List<AdPlacement> DefinedCustomRewardedInterstitialAdPlacements { get; }

		event Action<IAdClient, AdPlacement> InterstitialAdCompleted;

		event Action<IAdClient, AdPlacement> RewardedAdSkipped;

		event Action<IAdClient, AdPlacement> RewardedAdCompleted;

		event Action<IAdClient, AdPlacement> RewardedInterstitialAdSkipped;

		event Action<IAdClient, AdPlacement> RewardedInterstitialAdCompleted;

		void Init();

		bool IsValidPlacement(AdPlacement placement, AdType type);

		void ShowBannerAd(BannerAdPosition position, BannerAdSize size);

		void HideBannerAd();

		void DestroyBannerAd();

		void ShowBannerAd(AdPlacement placement, BannerAdPosition position, BannerAdSize size);

		void HideBannerAd(AdPlacement placement);

		void DestroyBannerAd(AdPlacement placement);

		void LoadInterstitialAd();

		bool IsInterstitialAdReady();

		void ShowInterstitialAd();

		void LoadInterstitialAd(AdPlacement placement);

		bool IsInterstitialAdReady(AdPlacement placement);

		void ShowInterstitialAd(AdPlacement placement);

		void LoadRewardedAd();

		bool IsRewardedAdReady();

		void ShowRewardedAd();

		void LoadRewardedAd(AdPlacement placement);

		bool IsRewardedAdReady(AdPlacement placement);

		void ShowRewardedAd(AdPlacement placement);

		void LoadRewardedInterstitialAd(AdPlacement placement);

		bool IsRewardedInterstitialAdReady(AdPlacement placement);

		void ShowRewardedInterstitialAd(AdPlacement placement);
	}
}
