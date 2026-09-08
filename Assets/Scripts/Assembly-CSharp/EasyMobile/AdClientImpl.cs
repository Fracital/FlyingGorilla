using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace EasyMobile
{
	public abstract class AdClientImpl : IAdClient, IConsentRequirable
	{
		protected bool mIsInitialized;

		[CompilerGenerated]
		private Action<IAdClient, AdPlacement> m_InterstitialAdCompleted;

		[CompilerGenerated]
		private Action<IAdClient, AdPlacement> m_RewardedAdSkipped;

		[CompilerGenerated]
		private Action<IAdClient, AdPlacement> m_RewardedAdCompleted;

		[CompilerGenerated]
		private Action<IAdClient, AdPlacement> m_RewardedInterstitialAdSkipped;

		[CompilerGenerated]
		private Action<IAdClient, AdPlacement> m_RewardedInterstitialAdCompleted;

		[CompilerGenerated]
		private Action<ConsentStatus> m_DataPrivacyConsentUpdated;

		public abstract bool IsSdkAvail { get; }

		protected abstract string NoSdkMessage { get; }

		public abstract AdNetwork Network { get; }

		public abstract bool IsBannerAdSupported { get; }

		public abstract bool IsInterstitialAdSupported { get; }

		public abstract bool IsRewardedAdSupported { get; }

		public List<AdPlacement> DefinedCustomInterstitialAdPlacements => null;

		public List<AdPlacement> DefinedCustomRewardedAdPlacements => null;

		public List<AdPlacement> DefinedCustomRewardedInterstitialAdPlacements => null;

		protected abstract Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict { get; }

		protected abstract Dictionary<AdPlacement, AdId> CustomRewardedAdsDict { get; }

		protected virtual Dictionary<AdPlacement, AdId> CustomRewardedInterstitialAdsDict => null;

		public virtual bool IsInitialized => false;

		public virtual ConsentStatus DataPrivacyConsent
		{
			get
			{
				return ConsentStatus.Unknown;
			}
			private set
			{
			}
		}

		protected abstract string DataPrivacyConsentSaveKey { get; }

		public event Action<IAdClient, AdPlacement> InterstitialAdCompleted
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<IAdClient, AdPlacement> RewardedAdSkipped
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<IAdClient, AdPlacement> RewardedAdCompleted
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<IAdClient, AdPlacement> RewardedInterstitialAdSkipped
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<IAdClient, AdPlacement> RewardedInterstitialAdCompleted
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public event Action<ConsentStatus> DataPrivacyConsentUpdated
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public abstract bool IsValidPlacement(AdPlacement placement, AdType type);

		protected abstract void InternalInit();

		protected abstract void InternalShowBannerAd(AdPlacement placement, BannerAdPosition position, BannerAdSize size);

		protected abstract void InternalHideBannerAd(AdPlacement placement);

		protected abstract void InternalDestroyBannerAd(AdPlacement placement);

		protected abstract void InternalLoadInterstitialAd(AdPlacement placement);

		protected abstract bool InternalIsInterstitialAdReady(AdPlacement placement);

		protected abstract void InternalShowInterstitialAd(AdPlacement placement);

		protected abstract void InternalLoadRewardedAd(AdPlacement placement);

		protected abstract bool InternalIsRewardedAdReady(AdPlacement placement);

		protected abstract void InternalShowRewardedAd(AdPlacement placement);

		protected virtual void InternalLoadRewardedInterstitialAd(AdPlacement placement)
		{
		}

		protected virtual bool InternalIsRewardedInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		protected virtual void InternalShowRewardedInterstitialAd(AdPlacement placement)
		{
		}

		public virtual void Init()
		{
		}

		public virtual void ShowBannerAd(BannerAdPosition position, BannerAdSize size)
		{
		}

		public virtual void ShowBannerAd(AdPlacement placement, BannerAdPosition position, BannerAdSize size)
		{
		}

		public virtual void HideBannerAd()
		{
		}

		public virtual void HideBannerAd(AdPlacement placement)
		{
		}

		public virtual void DestroyBannerAd()
		{
		}

		public virtual void DestroyBannerAd(AdPlacement placement)
		{
		}

		public virtual void LoadInterstitialAd()
		{
		}

		public virtual void LoadInterstitialAd(AdPlacement placement)
		{
		}

		public virtual bool IsInterstitialAdReady()
		{
			return false;
		}

		public virtual bool IsInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		public virtual void ShowInterstitialAd()
		{
		}

		public virtual void ShowInterstitialAd(AdPlacement placement)
		{
		}

		public virtual void LoadRewardedAd()
		{
		}

		public virtual void LoadRewardedAd(AdPlacement placement)
		{
		}

		public virtual void LoadRewardedInterstitialAd()
		{
		}

		public virtual void LoadRewardedInterstitialAd(AdPlacement placement)
		{
		}

		public virtual bool IsRewardedAdReady()
		{
			return false;
		}

		public virtual bool IsRewardedAdReady(AdPlacement placement)
		{
			return false;
		}

		public virtual bool IsRewardedInterstitialAdReady()
		{
			return false;
		}

		public virtual bool IsRewardedInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		public virtual void ShowRewardedAd()
		{
		}

		public virtual void ShowRewardedAd(AdPlacement placement)
		{
		}

		public virtual void ShowRewardedInterstitialAd()
		{
		}

		public virtual void ShowRewardedInterstitialAd(AdPlacement placement)
		{
		}

		protected virtual void OnInterstitialAdCompleted(AdPlacement placement)
		{
		}

		protected virtual void OnRewardedAdSkipped(AdPlacement placement)
		{
		}

		protected virtual void OnRewardedAdCompleted(AdPlacement placement)
		{
		}

		protected virtual void OnRewardedInterstitialAdSkipped(AdPlacement placement)
		{
		}

		protected virtual void OnRewardedInterstitialAdCompleted(AdPlacement placement)
		{
		}

		protected virtual string FindIdForPlacement(Dictionary<AdPlacement, AdId> dict, AdPlacement placement)
		{
			return null;
		}

		protected virtual bool CheckInitialize(bool logMessage = true)
		{
			return false;
		}

		protected List<AdPlacement> GetCustomPlacementsFromDefinedDict(Dictionary<AdPlacement, AdId> dict)
		{
			return null;
		}

		public virtual void GrantDataPrivacyConsent()
		{
		}

		public virtual void RevokeDataPrivacyConsent()
		{
		}

		protected virtual ConsentStatus ReadDataPrivacyConsent()
		{
			return ConsentStatus.Unknown;
		}

		protected virtual void SaveDataPrivacyConsent(ConsentStatus consent)
		{
		}

		protected virtual ConsentStatus GetApplicableDataPrivacyConsent()
		{
			return ConsentStatus.Unknown;
		}

		protected abstract void ApplyDataPrivacyConsent(ConsentStatus consent);
	}
}
