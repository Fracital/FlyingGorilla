using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class AdColonySettings : AdNetworkSettings
	{
		[SerializeField]
		private AdId mAppId;

		[SerializeField]
		private AdOrientation mOrientation;

		[SerializeField]
		private bool mEnableRewardedAdPrePopup;

		[SerializeField]
		private bool mEnableRewardedAdPostPopup;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private AdId mDefaultBannerAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomBannerAdIds;

		public AdId AppId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdOrientation Orientation
		{
			get
			{
				return AdOrientation.AdOrientationPortrait;
			}
			set
			{
			}
		}

		public bool EnableRewardedAdPrePopup
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool EnableRewardedAdPostPopup
		{
			get
			{
				return false;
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

		public AdId DefaultBannerAdId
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

		public Dictionary<AdPlacement, AdId> CustomBannerAdIds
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
}
