using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class ChartboostSettings : AdNetworkSettings
	{
		[SerializeField]
		private AdPlacement[] mCustomInterstitialPlacements;

		[SerializeField]
		private AdPlacement[] mCustomRewardedPlacements;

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
	}
}
