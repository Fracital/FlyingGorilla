using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class IAPSettings
	{
		[SerializeField]
		private bool mAutoInit;

		[SerializeField]
		private IAPAndroidStore mTargetAndroidStore;

		[SerializeField]
		private bool mSimulateAppleAskToBuy;

		[SerializeField]
		private bool mInterceptApplePromotionalPurchases;

		[SerializeField]
		private bool mEnableAmazonSandboxTesting;

		[SerializeField]
		private bool mValidateAppleReceipt;

		[SerializeField]
		private bool mValidateGooglePlayReceipt;

		[SerializeField]
		private IAPProduct[] mProducts;

		public bool IsAutoInit
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public IAPAndroidStore TargetAndroidStore => IAPAndroidStore.GooglePlay;

		public bool SimulateAppleAskToBuy
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool InterceptApplePromotionalPurchases
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool EnableAmazonSandboxTesting
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool ValidateAppleReceipt
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool ValidateGooglePlayReceipt
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public IAPProduct[] Products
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
