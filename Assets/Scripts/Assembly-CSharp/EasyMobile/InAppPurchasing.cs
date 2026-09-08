using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.Purchasing.Security;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	public class InAppPurchasing : MonoBehaviour
	{
		public enum PrePurchaseProcessResult
		{
			Proceed = 0,
			Suspend = 1,
			Abort = 2
		}

		public delegate PrePurchaseProcessResult PrePurchaseProcessing(PurchaseEventArgs args);

		private class StoreListener : IStoreListener
		{
			public void OnInitialized(IStoreController controller, IExtensionProvider extensions)
			{
			}

			public void OnInitializeFailed(InitializationFailureReason error)
			{
			}

			// IAP API COMPAT: required by the newer IStoreListener; v3.10 had only the 1-arg form.
			// IAP API COMPAT: Body stays empty, matching the v3.10 no-op.
			public void OnInitializeFailed(InitializationFailureReason error, string message = null)
			{
			}

			public void OnPurchaseFailed(Product product, PurchaseFailureReason failureReason)
			{
			}

			public PurchaseProcessingResult ProcessPurchase(PurchaseEventArgs args)
			{
				return PurchaseProcessingResult.Complete;
			}
		}

		public const string PROCESSING_PURCHASE_ABORT = "PROCESSING_PURCHASE_ABORT";

		public const string PROCESSING_PURCHASE_INVALID_RECEIPT = "PROCESSING_PURCHASE_INVALID_RECEIPT";

		public const string CONFIRM_PENDING_PURCHASE_FAILED = "CONFIRM_PENDING_PURCHASE_FAILED";

		[CompilerGenerated]
		private static Action m_InitializeSucceeded;

		[CompilerGenerated]
		private static Action m_InitializeFailed;

		[CompilerGenerated]
		private static Action<IAPProduct> m_PurchaseCompleted;

		[CompilerGenerated]
		private static Action<IAPProduct, string> m_PurchaseFailed;

		[CompilerGenerated]
		private static Action<IAPProduct> m_PurchaseDeferred;

		[CompilerGenerated]
		private static Action<IAPProduct> m_PromotionalPurchaseIntercepted;

		[CompilerGenerated]
		private static Action m_RestoreCompleted;

		[CompilerGenerated]
		private static Action m_RestoreFailed;

		private static ConfigurationBuilder sBuilder;

		private static IStoreController sStoreController;

		private static IExtensionProvider sStoreExtensionProvider;

		private static IAppleExtensions sAppleExtensions;

		private static IGooglePlayStoreExtensions sGooglePlayStoreExtensions;

		// IAP API COMPAT: IAmazonExtensions was removed from Unity IAP. This field was never read
		// IAP API COMPAT: (the Amazon store is not used by this title), so it is dropped rather than
		// IAP API COMPAT: stubbed. Restore it if Amazon support is ever reinstated.

		private static StoreListener sStoreListener;

		private static bool sIsInitializing;

		private static PrePurchaseProcessing sPrePurchaseProcessDel;

		public static InAppPurchasing Instance { get; private set; }

		public static ConfigurationBuilder Builder => null;

		public static IStoreController StoreController => null;

		public static IExtensionProvider StoreExtensionProvider => null;

		public static IAppleExtensions AppleStoreExtensions => null;

		public static IGooglePlayStoreExtensions GooglePlayStoreExtensions => null;

		// IAP API COMPAT: AmazonStoreExtensions removed with IAmazonExtensions. It had zero callers
		// IAP API COMPAT: in this project and returned null unconditionally, so nothing observable
		// IAP API COMPAT: changes. IGooglePlayStoreExtensions still exists and is left intact.

		public static event Action InitializeSucceeded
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

		public static event Action InitializeFailed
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

		public static event Action<IAPProduct> PurchaseCompleted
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

		public static event Action<IAPProduct, string> PurchaseFailed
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

		public static event Action<IAPProduct> PurchaseDeferred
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

		public static event Action<IAPProduct> PromotionalPurchaseIntercepted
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

		public static event Action RestoreCompleted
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

		public static event Action RestoreFailed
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

		private void Awake()
		{
		}

		private void Start()
		{
		}

		public static void InitializePurchasing()
		{
		}

		public static bool IsInitialized()
		{
			return false;
		}

		public static void Purchase(IAPProduct product)
		{
		}

		public static void Purchase(string productName)
		{
		}

		public static void PurchaseWithId(string productId)
		{
		}

		public static void RestorePurchases()
		{
		}

		public static bool IsProductOwned(string productName)
		{
			return false;
		}

		public static bool IsProductWithIdOwned(string productId)
		{
			return false;
		}

		public static bool IsProductOwned(IAPProduct product)
		{
			return false;
		}

		public static void RefreshAppleAppReceipt(Action<string> successCallback, Action errorCallback)
		{
		}

		public static void SetSimulateAppleAskToBuy(bool shouldSimulate)
		{
		}

		public static void ContinueApplePromotionalPurchases()
		{
		}

		public static void SetAppleStorePromotionVisibility(string productName, bool visible)
		{
		}

		public static void SetAppleStorePromotionVisibilityWithId(string productId, bool visible)
		{
		}

		public static void SetAppleStorePromotionVisibility(IAPProduct product, bool visible)
		{
		}

		public static void SetAppleStorePromotionOrder(List<IAPProduct> products)
		{
		}

		public static IAPProduct[] GetAllIAPProducts()
		{
			return null;
		}

		public static IAPProduct GetIAPProductByName(string productName)
		{
			return null;
		}

		public static IAPProduct GetIAPProductById(string productId)
		{
			return null;
		}

		public static Product GetProduct(string productName)
		{
			return null;
		}

		public static Product GetProductWithId(string productId)
		{
			return null;
		}

		public static Product GetProduct(IAPProduct product)
		{
			return null;
		}

		public static ProductMetadata GetProductLocalizedData(string productName)
		{
			return null;
		}

		public static ProductMetadata GetProductLocalizedDataWithId(string productId)
		{
			return null;
		}

		public static ProductMetadata GetProductLocalizedData(IAPProduct product)
		{
			return null;
		}

		public static AppleInAppPurchaseReceipt GetAppleIAPReceipt(string productName)
		{
			return null;
		}

		public static AppleInAppPurchaseReceipt GetAppleIAPReceiptWithId(string productId)
		{
			return null;
		}

		public static AppleInAppPurchaseReceipt GetAppleIAPReceipt(IAPProduct product)
		{
			return null;
		}

		public static GooglePlayReceipt GetGooglePlayReceipt(string productName)
		{
			return null;
		}

		public static GooglePlayReceipt GetGooglePlayReceiptWithId(string productId)
		{
			return null;
		}

		public static GooglePlayReceipt GetGooglePlayReceipt(IAPProduct product)
		{
			return null;
		}

		public static IPurchaseReceipt GetPurchaseReceipt(string productName)
		{
			return null;
		}

		public static IPurchaseReceipt GetPurchaseReceiptWithId(string produtId)
		{
			return null;
		}

		public static IPurchaseReceipt GetPurchaseReceipt(IAPProduct product)
		{
			return null;
		}

		public static AppleReceipt GetAppleAppReceipt()
		{
			return null;
		}

		public static SubscriptionInfo GetSubscriptionInfo(string productName)
		{
			return null;
		}

		public static SubscriptionInfo GetSubscriptionInfoWithId(string productId)
		{
			return null;
		}

		public static SubscriptionInfo GetSubscriptionInfo(IAPProduct product)
		{
			return null;
		}

		public static string GetStoreName(IAPStore store)
		{
			return null;
		}

		public static ProductType GetProductType(IAPProductType pType)
		{
			return ProductType.Consumable;
		}

		public static AndroidStore GetAndroidStore(IAPAndroidStore store)
		{
			return AndroidStore.GooglePlay;
		}

		public static AppStore GetAppStore(IAPAndroidStore store)
		{
			return AppStore.NotSpecified;
		}

		public static string GetAmazonUserId()
		{
			return null;
		}

		public static void ConfirmPendingPurchase(Product product, bool purchaseSuccess)
		{
		}

		public static void RegisterPrePurchaseProcessDelegate(PrePurchaseProcessing del)
		{
		}

		private static void OnApplePurchaseDeferred(Product product)
		{
		}

		private static void OnApplePromotionalPurchase(Product product)
		{
		}

		private static bool IsReceiptValidationEnabled()
		{
			return false;
		}

		private static bool ValidateReceipt(string receipt, out IPurchaseReceipt[] purchaseReceipts, bool logReceiptContent = false)
		{
			purchaseReceipts = null;
			return false;
		}

		[Obsolete("This method is mainly for checking if the product was bought with UnityIAP version 1.19+, a task not needed now.")]
		private static bool IsProductAvailableForSubscriptionManager(string receipt)
		{
			return false;
		}
	}
}
