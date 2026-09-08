using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class FairBidSettings : AdNetworkSettings
	{
		[SerializeField]
		private string mPublisherId;

		[SerializeField]
		private bool mShowTestSuite;

		[SerializeField]
		private string mDefaultBannerId;

		[SerializeField]
		private string mDefaultInterstitialAdId;

		[SerializeField]
		private string mDefaultRewardedAdId;

		[SerializeField]
		private AdPlacement[] mCustomBannerPlacements;

		[SerializeField]
		private AdPlacement[] mCustomInterstitialPlacements;

		[SerializeField]
		private AdPlacement[] mCustomRewardedPlacements;

		public string PublisherId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string DefaultBannerId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string DefaultInterstitialAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string DefaultRewardedAdId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdPlacement[] CustomBannerPlacements
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdPlacement[] CustomInterstitialPlacements
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public AdPlacement[] CustomRewardedPlacements
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool ShowTestSuite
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
