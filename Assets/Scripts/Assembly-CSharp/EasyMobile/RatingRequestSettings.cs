using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class RatingRequestSettings
	{
		[SerializeField]
		private RatingDialogContent mDefaultRatingDialogContent;

		[Range(0f, 5f)]
		[SerializeField]
		private uint mMinimumAcceptedStars;

		[SerializeField]
		private string mSupportEmail;

		[SerializeField]
		private string mIosAppId;

		[SerializeField]
		[Range(3f, 100f)]
		private uint mAnnualCap;

		[SerializeField]
		[Range(0f, 365f)]
		private uint mDelayAfterInstallation;

		[Range(0f, 365f)]
		[SerializeField]
		private uint mCoolingOffPeriod;

		[SerializeField]
		private bool mIgnoreContraintsInDevelopment;

		public RatingDialogContent DefaultRatingDialogContent
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public uint MinimumAcceptedStars
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public string SupportEmail
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string IosAppId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public uint AnnualCap
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public uint DelayAfterInstallation
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public uint CoolingOffPeriod
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public bool IgnoreConstraintsInDevelopment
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
