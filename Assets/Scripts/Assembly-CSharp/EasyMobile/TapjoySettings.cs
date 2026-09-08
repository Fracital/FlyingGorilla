using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class TapjoySettings : AdNetworkSettings
	{
		[SerializeField]
		private bool mAutoReconnect;

		[SerializeField]
		[Range(5f, 100f)]
		private float mAutoReconnectInterval;

		[SerializeField]
		private AdId mDefaultInterstitialAdId;

		[SerializeField]
		private AdId mDefaultRewardedAdId;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomInterstitialAdIds;

		[SerializeField]
		private Dictionary_AdPlacement_AdId mCustomRewardedAdIds;

		public bool EnableAutoReconnect
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public float AutoReconnectInterval
		{
			get
			{
				return 0f;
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
	}
}
