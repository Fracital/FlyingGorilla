using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class MoPubSettings : AdNetworkSettings
	{
		public enum SupportedNetwork
		{
			None = 0,
			AdColony = 1,
			AdMob = 2,
			AppLovin = 3,
			Chartboost = 4,
			Facebook = 5,
			Furry = 6,
			IronSource = 7,
			Pangle = 8,
			TapJoy = 9,
			Snap = 10,
			Tapjoy = 11,
			UnityAds = 12,
			Verizon = 13,
			Vungle = 14
		}

		public enum LogLevel
		{
			Debug = 20,
			Info = 30,
			None = 70
		}

		[Serializable]
		public class MediatedNetwork
		{
			[SerializeField]
			[Rename("Is Supported Network")]
			private bool mIsSupportedNetwork;

			[SerializeField]
			[Rename("Network Name")]
			private SupportedNetwork mSupportedNetworkName;

			[SerializeField]
			private string mAdapterConfigurationClassName;

			[SerializeField]
			private string mMediationSettingsClassName;

			[SerializeField]
			private StringStringSerializableDictionary mNetworkConfiguration;

			[SerializeField]
			private StringStringSerializableDictionary mMediationSettings;

			[SerializeField]
			private StringStringSerializableDictionary mMoPubRequestOption;

			public bool IsSupportedNetwork
			{
				get
				{
					return false;
				}
				set
				{
				}
			}

			public SupportedNetwork SupportedNetworkName
			{
				get
				{
					return SupportedNetwork.None;
				}
				set
				{
				}
			}

			public string AdapterConfigurationClassName
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public string MediationSettingsClassName
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public Dictionary<string, string> NetworkConfiguration
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public Dictionary<string, string> MediationSettings
			{
				get
				{
					return null;
				}
				set
				{
				}
			}

			public Dictionary<string, string> MoPubRequestOptions
			{
				get
				{
					return null;
				}
				set
				{
				}
			}
		}

		[SerializeField]
		private bool mReportAppOpen;

		[SerializeField]
		private string mITuneAppID;

		[SerializeField]
		private bool mEnableLocationPassing;

		[SerializeField]
		private bool mUseAdvancedSetting;

		[SerializeField]
		private bool mAllowLegitimateInterest;

		[SerializeField]
		private LogLevel mLogLevel;

		[SerializeField]
		private MediatedNetwork[] mMediatedNetworks;

		[SerializeField]
		private bool mAutoRequestConsent;

		[SerializeField]
		private bool mForceGdprApplicable;

		[SerializeField]
		private AdId mDefaultBannerId;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomBannerIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		public AdId DefaultBannerId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdId DefaultInterstitialAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdId DefaultRewardedAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Dictionary<AdPlacement, AdId> CustomBannerIds
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Dictionary<AdPlacement, AdId> CustomInterstitialAdIds
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Dictionary<AdPlacement, AdId> CustomRewardedAdIds
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool ReportAppOpen
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public string ITuneAppID
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool EnableLocationPassing
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool UseAdvancedSetting
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool AllowLegitimateInterest
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public LogLevel MoPubLogLevel
		{
			get
			{
				return (LogLevel)0;
			}
			set
			{
			}
		}

		public MediatedNetwork[] MediatedNetworks
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool AutoRequestConsent
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool ForceGdprApplicable
		{
			get
			{
				return false;
			}
			set
			{
			}
		}
	}
}
