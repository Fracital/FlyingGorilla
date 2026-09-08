using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using GoogleMobileAds.Api;

namespace EasyMobile
{
	public class AdMobClientImpl : AdClientImpl
	{
		public class AdInstance
		{
			internal virtual bool IsReady()
			{
				return false;
			}

			internal virtual void Show()
			{
			}

			internal virtual void Load()
			{
			}

			internal virtual void Destroy()
			{
			}
		}

		public class Ad<T> where T : AdInstance
		{
			public struct PlacementResult
			{
				public bool Found;

				public AdPlacement Placement;
			}

			protected Dictionary<AdPlacement, T> instances;

			protected ConsentStatus consentStatus;

			internal virtual string PlacementToId(AdPlacement placement)
			{
				return null;
			}

			internal T GetAdInstance(AdPlacement placement)
			{
				return null;
			}

			internal virtual T Load(AdPlacement placement)
			{
				return null;
			}

			internal virtual void Destroy(T ad)
			{
			}

			public void SetConsent(ConsentStatus consent)
			{
			}

			protected PlacementResult FindInstancePlacement(T instance)
			{
				return default;
			}
		}

		public class Banner : Ad<Banner.Instance>
		{
			public class Instance : AdInstance
			{
				[CompilerGenerated]
				private sealed class _003CCRLoad_003Ed__33 : IEnumerator<object>, IEnumerator, IDisposable
				{
					private int _003C_003E1__state;

					private object _003C_003E2__current;

					public float delay;

					public Instance _003C_003E4__this;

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
					public _003CCRLoad_003Ed__33(int _003C_003E1__state)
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

				private ConsentStatus consentStatus;

				private BannerAdPosition position;

				private BannerAdSize size;

				private string id;

				private bool loaded;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_ClosedEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdFailedToLoadEventArgs> m_FailToLoadEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_LoadedEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_OpeningEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

				private BannerView banner;

				internal AdPlacement Placement { get; private set; }

				internal event Action<Instance, object, EventArgs> ClosedEvent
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

				internal event Action<Instance, object, AdFailedToLoadEventArgs> FailToLoadEvent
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

				internal event Action<Instance, object, EventArgs> LoadedEvent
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

				internal event Action<Instance, object, EventArgs> OpeningEvent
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

				internal event Action<Instance, object, AdValueEventArgs> PaidEvent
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

				public Instance(string id, AdPlacement placement, BannerAdSize size, BannerAdPosition position, ConsentStatus consentStatus)
				{
				}

				internal void Hide()
				{
				}

				internal override bool IsReady()
				{
					return false;
				}

				internal override void Destroy()
				{
				}

				internal override void Load()
				{
				}

				internal override void Show()
				{
				}

				private void HandleClosed(object sender, EventArgs e)
				{
				}

				private void HandleFailToLoad(object sender, AdFailedToLoadEventArgs e)
				{
				}

				[IteratorStateMachine(typeof(_003CCRLoad_003Ed__33))]
				private IEnumerator CRLoad(float delay)
				{
					return null;
				}

				private void HandleLoaded(object sender, EventArgs e)
				{
				}

				private void HandleOpening(object sender, EventArgs e)
				{
				}

				private void HandlePaidEvent(object sender, AdValueEventArgs e)
				{
				}
			}

			private AdMobSettings mAdSettings;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_ClosedEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdFailedToLoadEventArgs> m_FailToLoadEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_LoadedEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_OpeningEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

			internal event Action<Instance, object, EventArgs> ClosedEvent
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

			internal event Action<Instance, object, AdFailedToLoadEventArgs> FailToLoadEvent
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

			internal event Action<Instance, object, EventArgs> LoadedEvent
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

			internal event Action<Instance, object, EventArgs> OpeningEvent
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

			internal event Action<Instance, object, AdValueEventArgs> PaidEvent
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

			public Banner(AdMobSettings mAdSettings)
			{
			}

			internal override string PlacementToId(AdPlacement placement)
			{
				return null;
			}

			internal override Instance Load(AdPlacement placement)
			{
				return null;
			}

			private void InternalInvokeClosedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeFailToLoadEvent(Instance instance, object obj, AdFailedToLoadEventArgs args)
			{
			}

			private void InternalInvokeLoadedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeOpeningEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokePaidEvent(Instance instance, object obj, AdValueEventArgs args)
			{
			}

			internal Instance Load(AdPlacement placement, BannerAdPosition position, BannerAdSize size)
			{
				return null;
			}

			internal override void Destroy(Instance ad)
			{
			}
		}

		public class Interstitial : Ad<Interstitial.Instance>
		{
			public class Instance : AdInstance
			{
				[CompilerGenerated]
				private Action<Instance> m_Completed;

				private ConsentStatus consentStatus;

				private string id;

				private InterstitialAd interstitialAd;

				[CompilerGenerated]
				private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_AdOpeningEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_AdLoadedEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdErrorEventArgs> m_FailToShowEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdFailedToLoadEventArgs> m_FailToLoadEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_RecordImpressionEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_ClosedEvent;

				internal AdPlacement Placement { get; private set; }

				public bool Shown { get; private set; }

				internal event Action<Instance> Completed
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

				public event Action<Instance, object, AdValueEventArgs> PaidEvent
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

				public event Action<Instance, object, EventArgs> AdOpeningEvent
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

				public event Action<Instance, object, EventArgs> AdLoadedEvent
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

				public event Action<Instance, object, AdErrorEventArgs> FailToShowEvent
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

				public event Action<Instance, object, AdFailedToLoadEventArgs> FailToLoadEvent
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

				public event Action<Instance, object, EventArgs> RecordImpressionEvent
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

				public event Action<Instance, object, EventArgs> ClosedEvent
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

				public Instance(string id, AdPlacement placement, ConsentStatus consentStatus)
				{
				}

				internal override bool IsReady()
				{
					return false;
				}

				internal override void Destroy()
				{
				}

				internal override void Show()
				{
				}

				internal override void Load()
				{
				}

				private void HandlePaidEvent(object sender, AdValueEventArgs e)
				{
				}

				private void HandleAdOpening(object sender, EventArgs e)
				{
				}

				private void HandleAdLoaded(object sender, EventArgs e)
				{
				}

				private void HandleFailToShow(object sender, AdErrorEventArgs e)
				{
				}

				private void HandleFailToLoad(object sender, AdFailedToLoadEventArgs e)
				{
				}

				private void HandleRecordImpression(object sender, EventArgs e)
				{
				}

				private void HandleClosed(object sender, EventArgs e)
				{
				}
			}

			[CompilerGenerated]
			private Action<Instance> m_Completed;

			private AdMobSettings mAdSettings;

			[CompilerGenerated]
			private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_AdOpeningEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_AdLoadedEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdErrorEventArgs> m_FailToShowEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdFailedToLoadEventArgs> m_FailToLoadEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_RecordImpressionEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_ClosedEvent;

			internal event Action<Instance> Completed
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

			public event Action<Instance, object, AdValueEventArgs> PaidEvent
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

			public event Action<Instance, object, EventArgs> AdOpeningEvent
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

			public event Action<Instance, object, EventArgs> AdLoadedEvent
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

			public event Action<Instance, object, AdErrorEventArgs> FailToShowEvent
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

			public event Action<Instance, object, AdFailedToLoadEventArgs> FailToLoadEvent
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

			public event Action<Instance, object, EventArgs> RecordImpressionEvent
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

			public event Action<Instance, object, EventArgs> ClosedEvent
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

			private void InternalInvokeCompleted(Instance instance)
			{
			}

			public Interstitial(AdMobSettings mAdSettings)
			{
			}

			internal override string PlacementToId(AdPlacement placement)
			{
				return null;
			}

			private void InternalInvokePaidEvent(Instance instance, object obj, AdValueEventArgs args)
			{
			}

			private void InternalInvokeAdOpeningEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeAdLoadedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeFailToShowEvent(Instance instance, object obj, AdErrorEventArgs args)
			{
			}

			private void InternalInvokeFailToLoadEvent(Instance instance, object obj, AdFailedToLoadEventArgs args)
			{
			}

			private void InternalInvokeRecordImpressionEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeClosedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			internal override Instance Load(AdPlacement placement)
			{
				return null;
			}

			internal override void Destroy(Instance ad)
			{
			}
		}

		public class Rewarded : Ad<Rewarded.Instance>
		{
			public class Instance : AdInstance
			{
				[CompilerGenerated]
				private Action<Instance> m_Completed;

				[CompilerGenerated]
				private Action<Instance> m_Skipped;

				private string id;

				private ConsentStatus consentStatus;

				[CompilerGenerated]
				private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_AdOpeningEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_AdLoadedEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdErrorEventArgs> m_FailToShowEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdFailedToLoadEventArgs> m_FailToLoadEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_RecordImpressionEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_ClosedEvent;

				[CompilerGenerated]
				private Action<Instance, object, Reward> m_RewardEvent;

				private RewardedAd rewardedAd;

				internal AdPlacement Placement { get; private set; }

				public bool Rewarded { get; private set; }

				public bool Shown { get; private set; }

				internal event Action<Instance> Completed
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

				internal event Action<Instance> Skipped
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

				public event Action<Instance, object, AdValueEventArgs> PaidEvent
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

				public event Action<Instance, object, EventArgs> AdOpeningEvent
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

				public event Action<Instance, object, EventArgs> AdLoadedEvent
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

				public event Action<Instance, object, AdErrorEventArgs> FailToShowEvent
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

				public event Action<Instance, object, AdFailedToLoadEventArgs> FailToLoadEvent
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

				public event Action<Instance, object, EventArgs> RecordImpressionEvent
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

				public event Action<Instance, object, EventArgs> ClosedEvent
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

				public event Action<Instance, object, Reward> RewardEvent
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

				public Instance(string id, AdPlacement placement, ConsentStatus consentStatus)
				{
				}

				internal override bool IsReady()
				{
					return false;
				}

				internal override void Show()
				{
				}

				internal override void Destroy()
				{
				}

				internal override void Load()
				{
				}

				private void HandlePaidEvent(object sender, AdValueEventArgs e)
				{
				}

				private void HandleAdOpening(object sender, EventArgs e)
				{
				}

				private void HandleAdLoaded(object sender, EventArgs e)
				{
				}

				private void HandleFailToShow(object sender, AdErrorEventArgs e)
				{
				}

				private void HandleFailToLoad(object sender, AdFailedToLoadEventArgs e)
				{
				}

				private void HandleRecordImpression(object sender, EventArgs e)
				{
				}

				private void HandleClosed(object sender, EventArgs e)
				{
				}

				private void HandleRewardEvent(object sender, Reward e)
				{
				}
			}

			private AdMobSettings mAdSettings;

			[CompilerGenerated]
			private Action<Instance> m_Completed;

			[CompilerGenerated]
			private Action<Instance> m_Skipped;

			[CompilerGenerated]
			private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_AdOpeningEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_AdLoadedEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdErrorEventArgs> m_FailToShowEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdFailedToLoadEventArgs> m_FailToLoadEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_RecordImpressionEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_ClosedEvent;

			[CompilerGenerated]
			private Action<Instance, object, Reward> m_RewardEvent;

			internal event Action<Instance> Completed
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

			internal event Action<Instance> Skipped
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

			public event Action<Instance, object, AdValueEventArgs> PaidEvent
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

			public event Action<Instance, object, EventArgs> AdOpeningEvent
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

			public event Action<Instance, object, EventArgs> AdLoadedEvent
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

			public event Action<Instance, object, AdErrorEventArgs> FailToShowEvent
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

			public event Action<Instance, object, AdFailedToLoadEventArgs> FailToLoadEvent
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

			public event Action<Instance, object, EventArgs> RecordImpressionEvent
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

			public event Action<Instance, object, EventArgs> ClosedEvent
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

			public event Action<Instance, object, Reward> RewardEvent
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

			private void InternalInvokeCompleted(Instance instance)
			{
			}

			private void InternalInvokeSkipped(Instance instance)
			{
			}

			public Rewarded(AdMobSettings mAdSettings)
			{
			}

			internal override string PlacementToId(AdPlacement placement)
			{
				return null;
			}

			private void InternalInvokePaidEvent(Instance instance, object obj, AdValueEventArgs args)
			{
			}

			private void InternalInvokeAdOpeningEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeAdLoadedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeFailToShowEvent(Instance instance, object obj, AdErrorEventArgs args)
			{
			}

			private void InternalInvokeFailToLoadEvent(Instance instance, object obj, AdFailedToLoadEventArgs args)
			{
			}

			private void InternalInvokeRecordImpressionEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeClosedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeRewardEvent(Instance instance, object obj, Reward reward)
			{
			}

			internal override Instance Load(AdPlacement placement)
			{
				return null;
			}

			internal override void Destroy(Instance ad)
			{
			}
		}

		public class RewardedInterstitial : Ad<RewardedInterstitial.Instance>
		{
			public class Instance : AdInstance
			{
				[CompilerGenerated]
				private Action<Instance> m_Completed;

				[CompilerGenerated]
				private Action<Instance> m_Skipped;

				private string id;

				private ConsentStatus consentStatus;

				[CompilerGenerated]
				private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

				[CompilerGenerated]
				private Action<Instance> m_AdLoadedEvent;

				[CompilerGenerated]
				private Action<Instance, object, AdErrorEventArgs> m_FailToShowEvent;

				[CompilerGenerated]
				private Action<Instance, AdFailedToLoadEventArgs> m_FailToLoadEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_RecordImpressionEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_ClosedEvent;

				[CompilerGenerated]
				private Action<Instance, Reward> m_RewardEvent;

				[CompilerGenerated]
				private Action<Instance, object, EventArgs> m_ShownEvent;

				private RewardedInterstitialAd rewardedAd;

				internal AdPlacement Placement { get; private set; }

				public bool Rewarded { get; private set; }

				public bool Shown { get; private set; }

				internal event Action<Instance> Completed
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

				internal event Action<Instance> Skipped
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

				internal event Action<Instance, object, AdValueEventArgs> PaidEvent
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

				internal event Action<Instance> AdLoadedEvent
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

				internal event Action<Instance, object, AdErrorEventArgs> FailToShowEvent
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

				internal event Action<Instance, AdFailedToLoadEventArgs> FailToLoadEvent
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

				internal event Action<Instance, object, EventArgs> RecordImpressionEvent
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

				internal event Action<Instance, object, EventArgs> ClosedEvent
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

				internal event Action<Instance, Reward> RewardEvent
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

				internal event Action<Instance, object, EventArgs> ShownEvent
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

				public Instance(string id, AdPlacement placement, ConsentStatus consentStatus)
				{
				}

				internal override bool IsReady()
				{
					return false;
				}

				internal override void Show()
				{
				}

				internal override void Destroy()
				{
				}

				internal override void Load()
				{
				}

				private void HandlePaidEvent(object sender, AdValueEventArgs e)
				{
				}

				private void HandleAdLoaded(RewardedInterstitialAd rewardedAd, AdFailedToLoadEventArgs failedToLoad)
				{
				}

				private void HandleShown(object sender, EventArgs e)
				{
				}

				private void HandleFailToShow(object sender, AdErrorEventArgs e)
				{
				}

				private void HandleFailToLoad(AdFailedToLoadEventArgs e)
				{
				}

				private void HandleRecordImpression(object sender, EventArgs e)
				{
				}

				private void HandleClosed(object sender, EventArgs e)
				{
				}

				private void HandleRewardEvent(Reward e)
				{
				}
			}

			private AdMobSettings mAdSettings;

			[CompilerGenerated]
			private Action<Instance> m_Completed;

			[CompilerGenerated]
			private Action<Instance> m_Skipped;

			[CompilerGenerated]
			private Action<Instance, object, AdValueEventArgs> m_PaidEvent;

			[CompilerGenerated]
			private Action<Instance> m_AdLoadedEvent;

			[CompilerGenerated]
			private Action<Instance, object, AdErrorEventArgs> m_FailToShowEvent;

			[CompilerGenerated]
			private Action<Instance, AdFailedToLoadEventArgs> m_FailToLoadEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_RecordImpressionEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_ClosedEvent;

			[CompilerGenerated]
			private Action<Instance, Reward> m_RewardEvent;

			[CompilerGenerated]
			private Action<Instance, object, EventArgs> m_ShownEvent;

			internal event Action<Instance> Completed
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

			internal event Action<Instance> Skipped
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

			internal event Action<Instance, object, AdValueEventArgs> PaidEvent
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

			internal event Action<Instance> AdLoadedEvent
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

			internal event Action<Instance, object, AdErrorEventArgs> FailToShowEvent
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

			internal event Action<Instance, AdFailedToLoadEventArgs> FailToLoadEvent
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

			internal event Action<Instance, object, EventArgs> RecordImpressionEvent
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

			internal event Action<Instance, object, EventArgs> ClosedEvent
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

			internal event Action<Instance, Reward> RewardEvent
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

			internal event Action<Instance, object, EventArgs> ShownEvent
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

			private void InternalInvokeCompleted(Instance instance)
			{
			}

			private void InternalInvokeSkipped(Instance instance)
			{
			}

			public RewardedInterstitial(AdMobSettings mAdSettings)
			{
			}

			internal override string PlacementToId(AdPlacement placement)
			{
				return null;
			}

			private void InternalInvokePaidEvent(Instance instance, object obj, AdValueEventArgs args)
			{
			}

			private void InternalInvokeAdLoadedEvent(Instance instance)
			{
			}

			private void InternalInvokeFailToShowEvent(Instance instance, object obj, AdErrorEventArgs args)
			{
			}

			private void InternalInvokeFailToLoadEvent(Instance instance, AdFailedToLoadEventArgs args)
			{
			}

			private void InternalInvokeRecordImpressionEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeClosedEvent(Instance instance, object obj, EventArgs args)
			{
			}

			private void InternalInvokeRewardEvent(Instance instance, Reward reward)
			{
			}

			private void InternalInvokeShownEvent(Instance instance, object obj, EventArgs args)
			{
			}

			internal override Instance Load(AdPlacement placement)
			{
				return null;
			}

			internal override void Destroy(Instance ad)
			{
			}
		}

		private static class Utils
		{
			private static KeyValuePair<string, string> mNonPersonalizedPair;

			public static string CreateMD5(string input)
			{
				return null;
			}

			public static string GetTestDeviceId()
			{
				return null;
			}

			internal static AdId FindIdForPlacement(Dictionary<AdPlacement, AdId> idDict, AdPlacement placement)
			{
				return null;
			}

			internal static string GetIdString(AdId id)
			{
				return null;
			}

			internal static AdRequest CreateAdMobAdRequest(ConsentStatus consent)
			{
				return null;
			}

			public static TagForChildDirectedTreatment Convert(AdChildDirectedTreatment childTreatment)
			{
				return TagForChildDirectedTreatment.False;
			}

			public static AdSize Convert(BannerAdSize adSize)
			{
				return null;
			}

			public static AdPosition Convert(BannerAdPosition adPosition)
			{
				return AdPosition.Top;
			}
		}

		private const string NO_SDK_MESSAGE = "SDK missing. Please import the AdMob (Google Mobile Ads) plugin.";

		private static AdMobClientImpl sInstance;

		private Banner banner;

		private Rewarded rewarded;

		private Interstitial interstitial;

		private RewardedInterstitial rewardedInterstitial;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnBannerAdLoaded;

		[CompilerGenerated]
		private EventHandler<AdFailedToLoadEventArgs> m_OnBannerAdFailedToLoad;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnBannerAdOpening;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnBannerAdClosed;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnBannerAdLeavingApplication;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialAdLoaded;

		[CompilerGenerated]
		private EventHandler<AdFailedToLoadEventArgs> m_OnInterstitialAdFailedToLoad;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstititalAdOpening;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialAdClosed;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialAdLeavingApplication;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnRewardedAdLoaded;

		[CompilerGenerated]
		private EventHandler<AdFailedToLoadEventArgs> m_OnRewardedAdFailedToLoad;

		[CompilerGenerated]
		private EventHandler<AdErrorEventArgs> m_OnRewardedAdFailedToShow;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnRewardedAdOpening;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnRewardedAdStarted;

		[CompilerGenerated]
		private EventHandler<Reward> m_OnRewardedAdRewarded;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnRewardedAdClosed;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnRewardedAdLeavingApplication;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialRewardedAdLoaded;

		[CompilerGenerated]
		private EventHandler<AdFailedToLoadEventArgs> m_OnInterstitialRewardedAdFailedToLoad;

		[CompilerGenerated]
		private EventHandler<AdErrorEventArgs> m_OnInterstitialRewardedAdFailedToShow;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialRewardedAdOpening;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialRewardedAdStarted;

		[CompilerGenerated]
		private EventHandler<Reward> m_OnInterstitialRewardedAdRewarded;

		[CompilerGenerated]
		private EventHandler<EventArgs> m_OnInterstitialRewardedAdClosed;

		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_AdMob_DataPrivacyConsent";

		public Banner BannerAdProvider => null;

		public Rewarded RewardedAdProvider => null;

		public Interstitial InterstitialAdProvider => null;

		public RewardedInterstitial RewardedInterstitialAdProvider => null;

		private static AdMobSettings mAdSettings => null;

		public override bool IsSdkAvail => false;

		public override AdNetwork Network => AdNetwork.None;

		public override bool IsBannerAdSupported => false;

		public override bool IsInterstitialAdSupported => false;

		public override bool IsRewardedAdSupported => false;

		protected override string NoSdkMessage => null;

		protected override Dictionary<AdPlacement, AdId> CustomInterstitialAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedAdsDict => null;

		protected override Dictionary<AdPlacement, AdId> CustomRewardedInterstitialAdsDict => null;

		protected override string DataPrivacyConsentSaveKey => null;

		public event EventHandler<EventArgs> OnBannerAdLoaded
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

		public event EventHandler<AdFailedToLoadEventArgs> OnBannerAdFailedToLoad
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

		public event EventHandler<EventArgs> OnBannerAdOpening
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

		public event EventHandler<EventArgs> OnBannerAdClosed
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

		[Obsolete("Admob has removed all AdLeavingApplication events")]
		public event EventHandler<EventArgs> OnBannerAdLeavingApplication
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

		public event EventHandler<EventArgs> OnInterstitialAdLoaded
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

		public event EventHandler<AdFailedToLoadEventArgs> OnInterstitialAdFailedToLoad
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

		public event EventHandler<EventArgs> OnInterstititalAdOpening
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

		public event EventHandler<EventArgs> OnInterstitialAdClosed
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

		[Obsolete("Admob has removed all AdLeavingApplication events")]
		public event EventHandler<EventArgs> OnInterstitialAdLeavingApplication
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

		public event EventHandler<EventArgs> OnRewardedAdLoaded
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

		public event EventHandler<AdFailedToLoadEventArgs> OnRewardedAdFailedToLoad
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

		public event EventHandler<AdErrorEventArgs> OnRewardedAdFailedToShow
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

		public event EventHandler<EventArgs> OnRewardedAdOpening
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

		[Obsolete("Admob has removed this event")]
		public event EventHandler<EventArgs> OnRewardedAdStarted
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

		public event EventHandler<Reward> OnRewardedAdRewarded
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

		public event EventHandler<EventArgs> OnRewardedAdClosed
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

		[Obsolete("Admob has removed all AdLeavingApplication events")]
		public event EventHandler<EventArgs> OnRewardedAdLeavingApplication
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

		public event EventHandler<EventArgs> OnInterstitialRewardedAdLoaded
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

		public event EventHandler<AdFailedToLoadEventArgs> OnInterstitialRewardedAdFailedToLoad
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

		public event EventHandler<AdErrorEventArgs> OnInterstitialRewardedAdFailedToShow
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

		public event EventHandler<EventArgs> OnInterstitialRewardedAdOpening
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

		[Obsolete("Admob has removed this event")]
		public event EventHandler<EventArgs> OnInterstitialRewardedAdStarted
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

		public event EventHandler<Reward> OnInterstitialRewardedAdRewarded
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

		public event EventHandler<EventArgs> OnInterstitialRewardedAdClosed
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

		private AdMobClientImpl()
		{
		}

		public static AdMobClientImpl CreateClient()
		{
			return null;
		}

		private void InvokeBannerAdLoaded(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeBannerAdFailedToLoad(AdInstance instance, object sender, AdFailedToLoadEventArgs args)
		{
		}

		private void InvokeBannerAdOpening(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeBannerAdClosed(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeBannerAdLeavingApplication(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialAdLoaded(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialAdFailedToLoad(AdInstance instance, object sender, AdFailedToLoadEventArgs args)
		{
		}

		private void InvokeInterstititalAdOpening(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialAdClosed(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialAdLeavingApplication(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeRewardedAdLoaded(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeRewardedAdFailedToLoad(AdInstance instance, object sender, AdFailedToLoadEventArgs args)
		{
		}

		private void InvokeRewardedAdFailedToShow(AdInstance instance, object sender, AdErrorEventArgs args)
		{
		}

		private void InvokeRewardedAdOpening(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeRewardedAdStarted(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeRewardedAdRewarded(AdInstance instance, object sender, Reward reward)
		{
		}

		private void InvokeRewardedAdClosed(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeRewardedAdLeavingApplication(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialRewardedAdLoaded(AdInstance instance)
		{
		}

		private void InvokeInterstitialRewardedAdFailedToLoad(AdInstance instance, AdFailedToLoadEventArgs args)
		{
		}

		private void InvokeInterstitialRewardedAdFailedToShow(AdInstance instance, object sender, AdErrorEventArgs args)
		{
		}

		private void InvokeInterstitialRewardedAdOpening(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialRewardedAdStarted(AdInstance instance, object sender, EventArgs args)
		{
		}

		private void InvokeInterstitialRewardedAdRewarded(AdInstance instance, Reward reward)
		{
		}

		private void InvokeInterstitialRewardedAdClosed(AdInstance instance, object sender, EventArgs args)
		{
		}

		public override bool IsValidPlacement(AdPlacement placement, AdType type)
		{
			return false;
		}

		protected override void ApplyDataPrivacyConsent(ConsentStatus consent)
		{
		}

		protected override void InternalInit()
		{
		}

		private void HandleRewardedInterstitialSkipped(RewardedInterstitial.Instance instance)
		{
		}

		private void HandleRewardedInterstitialCompleted(RewardedInterstitial.Instance instance)
		{
		}

		private void HandleRewardedSkipped(Rewarded.Instance instance)
		{
		}

		private void HandleRewardedCompleted(Rewarded.Instance instance)
		{
		}

		private void HandleInterstitialCompleted(Interstitial.Instance instance)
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

		protected override void InternalDestroyBannerAd(AdPlacement placement)
		{
		}

		protected override void InternalHideBannerAd(AdPlacement placement)
		{
		}

		protected override void InternalShowInterstitialAd(AdPlacement placement)
		{
		}

		protected override void InternalShowRewardedAd(AdPlacement placement)
		{
		}

		protected override void InternalLoadRewardedInterstitialAd(AdPlacement placement)
		{
		}

		protected override bool InternalIsRewardedInterstitialAdReady(AdPlacement placement)
		{
			return false;
		}

		protected override void InternalShowRewardedInterstitialAd(AdPlacement placement)
		{
		}
	}
}
