using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	public class Advertising : MonoBehaviour
	{
		[CompilerGenerated]
		private sealed class _003CCRAutoLoadDefaultAds_003Ed__145 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public float delay;

			object IEnumerator<object>.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			object IEnumerator.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			[DebuggerHidden]
			public _003CCRAutoLoadDefaultAds_003Ed__145(int _003C_003E1__state)
			{
			}

			[DebuggerHidden]
			void IDisposable.Dispose()
			{
			}

			private bool MoveNext()
			{
				return false;
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}
		}

		[CompilerGenerated]
		private sealed class _003CCRAutoLoadAllAds_003Ed__146 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public float delay;

			private List<IAdClient> _003CavailableInterstitialNetworks_003E5__2;

			private List<IAdClient> _003CavailableRewardedNetworks_003E5__3;

			object IEnumerator<object>.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			object IEnumerator.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			[DebuggerHidden]
			public _003CCRAutoLoadAllAds_003Ed__146(int _003C_003E1__state)
			{
			}

			[DebuggerHidden]
			void IDisposable.Dispose()
			{
			}

			private bool MoveNext()
			{
				return false;
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}
		}

		private static AdColonyClientImpl sAdColonyClient;

		private static AdMobClientImpl sAdMobClient;

		private static AppLovinClientImpl sAppLovinClient;

		private static ChartboostClientImpl sChartboostClient;

		private static AudienceNetworkClientImpl sAudienceNetworkClient;

		private static FairBidClientImpl sFairBidClient;

		private static MoPubClientImpl sMoPubClient;

		private static IronSourceClientImpl sIronSourceClient;

		private static TapjoyClientImpl sTapjoyClient;

		private static UnityAdsClientImpl sUnityAdsClient;

		private static VungleClientImpl sVungleClient;

		private const string AD_REMOVE_STATUS_PPKEY = "EM_REMOVE_ADS";

		private const int AD_ENABLED = 1;

		private const int AD_DISABLED = -1;

		private const string INITIALIZATION_WARNING = "You need to initialize the Advertising module first";

		private static readonly float DEFAULT_TIMESTAMP;

		private static IEnumerator autoLoadAdsCoroutine;

		private static AutoAdLoadingMode currentAutoLoadAdsMode;

		private static float lastDefaultInterstitialAdLoadTimestamp;

		private static float lastDefaultRewardedAdLoadTimestamp;

		private static float lastDefaultRewardedInterstitialAdLoadTimestamp;

		private static Dictionary<string, float> lastCustomInterstitialAdsLoadTimestamp;

		private static Dictionary<string, float> lastCustomRewardedAdsLoadTimestamp;

		private static Dictionary<string, float> lastCustomRewardedInterstitialAdsLoadTimestamp;

		private static bool isUpdatingAutoLoadMode;

		private static Dictionary<AdNetwork, List<AdPlacement>> activeBannerAds;

		private static bool initialized;

		[CompilerGenerated]
		private static Action<InterstitialAdNetwork, AdPlacement> m_InterstitialAdCompleted;

		[CompilerGenerated]
		private static Action<RewardedAdNetwork, AdPlacement> m_RewardedAdSkipped;

		[CompilerGenerated]
		private static Action<RewardedAdNetwork, AdPlacement> m_RewardedAdCompleted;

		[CompilerGenerated]
		private static Action<RewardedInterstitialAdNetwork, AdPlacement> m_RewardedInterstitialAdSkipped;

		[CompilerGenerated]
		private static Action<RewardedInterstitialAdNetwork, AdPlacement> m_RewardedInterstitialAdCompleted;

		[CompilerGenerated]
		private static Action m_AdsRemoved;

		public static Advertising Instance { get; private set; }

		public static AdColonyClientImpl AdColonyClient => null;

		public static AdMobClientImpl AdMobClient => null;

		public static AppLovinClientImpl AppLovinClient => null;

		public static ChartboostClientImpl ChartboostClient => null;

		public static AudienceNetworkClientImpl AudienceNetworkClient => null;

		public static FairBidClientImpl FairBidClient => null;

		public static MoPubClientImpl MoPubClient => null;

		public static IronSourceClientImpl IronSourceClient => null;

		public static TapjoyClientImpl TapjoyClient => null;

		public static UnityAdsClientImpl UnityAdsClient => null;

		public static VungleClientImpl VungleClient => null;

		private static AdClientImpl DefaultBannerAdClient => null;

		private static AdClientImpl DefaultInterstitialAdClient => null;

		private static AdClientImpl DefaultRewardedAdClient => null;

		private static AdClientImpl DefaultRewardedInterstitialAdClient => null;

		public static ConsentStatus DataPrivacyConsent => ConsentStatus.Unknown;

		public static AutoAdLoadingMode AutoAdLoadingMode
		{
			get
			{
				return AutoAdLoadingMode.None;
			}
			set
			{
			}
		}

		public static event Action<InterstitialAdNetwork, AdPlacement> InterstitialAdCompleted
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

		public static event Action<RewardedAdNetwork, AdPlacement> RewardedAdSkipped
		{
			add
			{
				m_RewardedAdSkipped = (Action<RewardedAdNetwork, AdPlacement>)Delegate.Combine(m_RewardedAdSkipped, value);
			}
			remove
			{
				m_RewardedAdSkipped = (Action<RewardedAdNetwork, AdPlacement>)Delegate.Remove(m_RewardedAdSkipped, value);
			}
		}

		public static event Action<RewardedAdNetwork, AdPlacement> RewardedAdCompleted
		{
			add
			{
				m_RewardedAdCompleted = (Action<RewardedAdNetwork, AdPlacement>)Delegate.Combine(m_RewardedAdCompleted, value);
			}
			remove
			{
				m_RewardedAdCompleted = (Action<RewardedAdNetwork, AdPlacement>)Delegate.Remove(m_RewardedAdCompleted, value);
			}
		}

		public static event Action<RewardedInterstitialAdNetwork, AdPlacement> RewardedInterstitialAdSkipped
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

		public static event Action<RewardedInterstitialAdNetwork, AdPlacement> RewardedInterstitialAdCompleted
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

		public static event Action AdsRemoved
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

		public static event Action<ConsentStatus> DataPrivacyConsentUpdated
		{
			add
			{
			}
			remove
			{
			}
		}

		private static bool InitializationClientCheck()
		{
			return false;
		}

		private void Awake()
		{
		}

		private void Start()
		{
		}

		private void Update()
		{
		}

		public static void GrantDataPrivacyConsent()
		{
		}

		public static void GrantDataPrivacyConsent(AdNetwork adNetwork)
		{
		}

		public static void RevokeDataPrivacyConsent()
		{
		}

		public static void RevokeDataPrivacyConsent(AdNetwork adNetwork)
		{
		}

		public static ConsentStatus GetDataPrivacyConsent(AdNetwork adNetwork)
		{
			return ConsentStatus.Unknown;
		}

		public static void Initialize()
		{
		}

		public static bool IsInitialized()
		{
			return false;
		}

		public static void ShowBannerAd(BannerAdPosition position)
		{
		}

		public static void ShowBannerAd(BannerAdPosition position, BannerAdSize size)
		{
		}

		public static void ShowBannerAd(BannerAdNetwork adNetwork, BannerAdPosition position, BannerAdSize size)
		{
		}

		public static void ShowBannerAd(BannerAdNetwork adNetwork, AdPlacement placement, BannerAdPosition position, BannerAdSize size)
		{
		}

		public static void HideBannerAd()
		{
		}

		public static void HideBannerAd(BannerAdNetwork adNetwork, AdPlacement placement)
		{
		}

		public static void DestroyBannerAd()
		{
		}

		public static void DestroyBannerAd(BannerAdNetwork adNetwork, AdPlacement placement)
		{
		}

		public static void LoadInterstitialAd()
		{
		}

		public static void LoadInterstitialAd(AdPlacement placement)
		{
		}

		public static void LoadInterstitialAd(InterstitialAdNetwork adNetwork, AdPlacement placement)
		{
		}

		public static bool IsInterstitialAdReady()
		{
			return false;
		}

		public static bool IsInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		public static bool IsInterstitialAdReady(InterstitialAdNetwork adNetwork, AdPlacement placement)
		{
			return false;
		}

		public static void ShowInterstitialAd()
		{
		}

		public static void ShowInterstitialAd(AdPlacement placement)
		{
		}

		public static void ShowInterstitialAd(InterstitialAdNetwork adNetwork, AdPlacement placement)
		{
		}

		public static void LoadRewardedAd()
		{
		}

		public static void LoadRewardedAd(AdPlacement placement)
		{
		}

		public static void LoadRewardedAd(RewardedAdNetwork adNetwork, AdPlacement placement)
		{
		}

		// OFFLINE SHIM: no ad network ships with this export, so rewarded video is always
		// "ready" and showing one immediately runs the game's existing reward callbacks.
		public static bool IsRewardedAdReady()
		{
			return true;
		}

		public static bool IsRewardedAdReady(AdPlacement placement)
		{
			return true;
		}

		public static bool IsRewardedAdReady(RewardedAdNetwork adNetwork, AdPlacement placement)
		{
			return true;
		}

		public static void ShowRewardedAd()
		{
			GrantRewardedAd(default(RewardedAdNetwork), default(AdPlacement));
		}

		public static void ShowRewardedAd(AdPlacement placement)
		{
			GrantRewardedAd(default(RewardedAdNetwork), placement);
		}

		public static void ShowRewardedAd(RewardedAdNetwork adNetwork, AdPlacement placement)
		{
			GrantRewardedAd(adNetwork, placement);
		}

		private static void GrantRewardedAd(RewardedAdNetwork adNetwork, AdPlacement placement)
		{
			// Several call sites subscribe on every show and never unsubscribe (a v3.10 bug that
			// only bites now that the callback actually fires), so consume the handlers here.
			Action<RewardedAdNetwork, AdPlacement> action = m_RewardedAdCompleted;
			m_RewardedAdCompleted = null;
			if (action != null)
			{
				action(adNetwork, placement);
			}
		}

		public static void LoadRewardedInterstitialAd()
		{
		}

		public static void LoadRewardedInterstitialAd(AdPlacement placement)
		{
		}

		public static void LoadRewardedInterstitialAd(RewardedInterstitialAdNetwork adNetwork, AdPlacement placement)
		{
		}

		public static bool IsRewardedInterstitialAdReady()
		{
			return false;
		}

		public static bool IsRewardedInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		public static bool IsRewardedInterstitialAdReady(RewardedInterstitialAdNetwork adNetwork, AdPlacement placement)
		{
			return false;
		}

		public static void ShowRewardedInterstitialAd()
		{
		}

		public static void ShowRewardedInterstitialAd(AdPlacement placement)
		{
		}

		public static void ShowRewardedInterstitialAd(RewardedInterstitialAdNetwork adNetwork, AdPlacement placement)
		{
		}

		public static bool IsAdRemoved()
		{
			return false;
		}

		public static void RemoveAds(bool revokeConsents = false)
		{
		}

		public static void ResetRemoveAds()
		{
		}

		[Obsolete("This method was deprecated. Please use AutoAdLoadingMode property instead.")]
		public static bool IsAutoLoadDefaultAds()
		{
			return false;
		}

		[Obsolete("This method was deprecated. Please use AutoAdLoadingMode property instead.")]
		public static void EnableAutoLoadDefaultAds(bool isAutoLoad)
		{
		}

		[Obsolete("This method was deprecated. Please use AutoAdLoadingMode property instead.")]
		public static void SetAutoLoadDefaultAds(bool isAutoLoad)
		{
		}

		[Obsolete("This method was deprecated. Please use LoadInterstitialAd(InterstitialAdNetwork adNetwork, AdPlacement placement) instead.")]
		public static void LoadInterstitialAd(InterstitialAdNetwork adNetwork, AdLocation location)
		{
		}

		[Obsolete("This method was deprecated. Please use IsInterstitialAdReady(InterstitialAdNetwork adNetwork, AdPlacement placement) instead.")]
		public static bool IsInterstitialAdReady(InterstitialAdNetwork adNetwork, AdLocation location)
		{
			return false;
		}

		[Obsolete("This method was deprecated. Please use ShowInterstitialAd(InterstitialAdNetwork adNetwork, AdPlacement placement) instead.")]
		public static void ShowInterstitialAd(InterstitialAdNetwork adNetwork, AdLocation location)
		{
		}

		[Obsolete("This method was deprecated. Please use LoadRewardedAd(RewardedAdNetwork adNetwork, AdPlacement placement) instead.")]
		public static void LoadRewardedAd(RewardedAdNetwork adNetwork, AdLocation location)
		{
		}

		[Obsolete("This method was deprecated. Please use IsRewardedAdReady(RewardedAdNetwork adNetwork, AdPlacement placement) instead.")]
		public static bool IsRewardedAdReady(RewardedAdNetwork adNetwork, AdLocation location)
		{
			return false;
		}

		[Obsolete("This method was deprecated. Please use ShowRewardedAd(RewardedAdNetwork adNetwork, AdPlacement placement) instead.")]
		public static void ShowRewardedAd(RewardedAdNetwork adNetwork, AdLocation location)
		{
		}

		[IteratorStateMachine(typeof(_003CCRAutoLoadDefaultAds_003Ed__145))]
		private static IEnumerator CRAutoLoadDefaultAds(float delay = 0f)
		{
			return null;
		}

		[IteratorStateMachine(typeof(_003CCRAutoLoadAllAds_003Ed__146))]
		private static IEnumerator CRAutoLoadAllAds(float delay = 0f)
		{
			return null;
		}

		private static void LoadAllInterstitialAds(List<IAdClient> clients)
		{
		}

		private static void LoadAllRewardedAds(List<IAdClient> clients)
		{
		}

		private static void LoadAllRewardedInterstitialAds(List<IAdClient> clients)
		{
		}

		private static List<IAdClient> GetAvailableNetworks<T>()
		{
			return null;
		}

		private static void ShowBannerAd(IAdClient client, AdPlacement placement, BannerAdPosition position, BannerAdSize size)
		{
		}

		private static void HideBannerAd(IAdClient client, AdPlacement placement)
		{
		}

		private static void DestroyBannerAd(IAdClient client, AdPlacement placement)
		{
		}

		private static void DestroyAllBannerAds()
		{
		}

		private static void LoadInterstitialAd(IAdClient client, AdPlacement placement)
		{
		}

		private static bool IsInterstitialAdReady(IAdClient client, AdPlacement placement)
		{
			return false;
		}

		private static void ShowInterstitialAd(IAdClient client, AdPlacement placement)
		{
		}

		private static void LoadRewardedAd(IAdClient client, AdPlacement placement)
		{
		}

		private static void LoadRewardedInterstitialAd(IAdClient client, AdPlacement placement)
		{
		}

		private static bool IsRewardedAdReady(IAdClient client, AdPlacement placement)
		{
			return false;
		}

		private static bool IsRewardedInterstitialAdReady(IAdClient client, AdPlacement placement)
		{
			return false;
		}

		private static void ShowRewardedAd(IAdClient client, AdPlacement placement)
		{
		}

		private static void ShowRewardedInterstitialAd(IAdClient client, AdPlacement placement)
		{
		}

		private static void AddActiveBannerAd(AdNetwork network, AdPlacement placement)
		{
		}

		private static void RemoveActiveBannerAd(AdNetwork network, AdPlacement placement)
		{
		}

		private static void GrantAllNetworksDataPrivacyConsent()
		{
		}

		private static void RevokeAllNetworksDataPrivacyConsent()
		{
		}

		private static AdClientImpl GetAdClient(AdNetwork network)
		{
			return null;
		}

		private static AdClientImpl SetupAdClient(AdNetwork network)
		{
			return null;
		}

		private static AdClientImpl GetWorkableAdClient(AdNetwork network)
		{
			return null;
		}

		private static void SubscribeAdClientEvents(IAdClient client)
		{
		}

		private static void OnInternalInterstitialAdCompleted(IAdClient client, AdPlacement placement)
		{
		}

		private static void OnInternalRewardedAdSkipped(IAdClient client, AdPlacement placement)
		{
		}

		private static void OnInternalRewardedAdCompleted(IAdClient client, AdPlacement placement)
		{
		}

		private static void OnInternalRewardedInterstitialAdSkipped(IAdClient client, AdPlacement placement)
		{
		}

		private static void OnInternalRewardedInterstitialAdCompleted(IAdClient client, AdPlacement placement)
		{
		}
	}
}
