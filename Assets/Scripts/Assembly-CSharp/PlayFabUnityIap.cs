using System.Collections.Generic;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.Purchasing;

public class PlayFabUnityIap : IStoreListener
{
	public class JsonData
	{
		public string orderId;

		public string packageName;

		public string productId;

		public long purchaseTime;

		public int purchaseState;

		public string purchaseToken;
	}

	public class PayloadData
	{
		public JsonData JsonData;

		public string signature;

		public string json;

		public static PayloadData FromJson(string json)
		{
			PayloadData payloadData = JsonUtility.FromJson<PayloadData>(json);
			payloadData.JsonData = JsonUtility.FromJson<JsonData>(payloadData.json);
			return payloadData;
		}
	}

	public class GooglePurchase
	{
		public PayloadData PayloadData;

		public string Store;

		public string TransactionID;

		public string Payload;

		public static GooglePurchase FromJson(string json)
		{
			GooglePurchase googlePurchase = JsonUtility.FromJson<GooglePurchase>(json);
			googlePurchase.PayloadData = PayloadData.FromJson(googlePurchase.Payload);
			return googlePurchase;
		}
	}

	private static PlayFabUnityIap Instance = new PlayFabUnityIap();

	private IStoreController storeController;

	private IExtensionProvider extensionProvider;

	public bool IsInitialized
	{
		get
		{
			if (storeController == null || extensionProvider == null)
			{
				return false;
			}
			return PlayFabInventory.Catalog != null;
		}
	}

	public static void InitializeUnityIAPWithPlayFabCatalog(List<CatalogItem> catalogList)
	{
		if (Instance.IsInitialized)
		{
			return;
		}
		// OFFLINE SHIM: offline the catalog is null or empty. v3.10 called FindAll on it directly
		// OFFLINE SHIM: and then initialised the store with zero products.
		if (catalogList == null || catalogList.Count == 0)
		{
			OfflineBackend.Warn("IAP:Initialize", "no catalog, store not initialised");
			return;
		}
		ConfigurationBuilder configurationBuilder = ConfigurationBuilder.Instance(StandardPurchasingModule.Instance());
		foreach (CatalogItem item in catalogList.FindAll((CatalogItem x) => x.ItemClass == "Consumable"))
		{
			configurationBuilder.AddProduct(item.ItemId, ProductType.Consumable);
		}
		foreach (CatalogItem item2 in catalogList.FindAll((CatalogItem x) => x.ItemClass == "Durable"))
		{
			configurationBuilder.AddProduct(item2.ItemId, ProductType.NonConsumable);
		}
		foreach (CatalogItem item3 in catalogList.FindAll((CatalogItem x) => x.ItemClass == "Subscription"))
		{
			configurationBuilder.AddProduct(item3.ItemId, ProductType.Subscription);
		}
		UnityPurchasing.Initialize(Instance, configurationBuilder);
	}

	public static void PurchaseProductID(string productId)
	{
		if (!Instance.IsInitialized)
		{
			// v3.10 bug: warns but does not return, so the purchase is still initiated uninitialized.
			PopupUI.ShowToast("IAP Service is not initialized!");
			// OFFLINE SHIM: the v3.10 fall-through above then dereferenced a null storeController,
			// OFFLINE SHIM: so every shop button press threw NullReferenceException offline. The
			// OFFLINE SHIM: toast (the bug) is preserved; only the null deref is prevented.
			if (Instance.storeController == null)
			{
				OfflineBackend.Warn("IAP:PurchaseProductID", "store unavailable, purchase ignored");
				return;
			}
		}
		Instance.storeController.InitiatePurchase(productId);
	}

	public void OnInitialized(IStoreController controller, IExtensionProvider extensions)
	{
		storeController = controller;
		extensionProvider = extensions;
	}

	public void OnInitializeFailed(InitializationFailureReason error)
	{
		PopupUI.ShowToast("OnInitializeFailed InitializationFailureReason:" + error);
	}

	// IAP API COMPAT: v3.10 shipped an older Unity IAP whose IStoreListener declared only the
	// IAP API COMPAT: single-argument OnInitializeFailed. The package now also requires a
	// IAP API COMPAT: (reason, message) overload. Forwards to the v3.10 body so behavior is
	// IAP API COMPAT: unchanged; the extra message is appended only when the store supplies one.
	public void OnInitializeFailed(InitializationFailureReason error, string message = null)
	{
		if (string.IsNullOrEmpty(message))
		{
			OnInitializeFailed(error);
			return;
		}
		PopupUI.ShowToast("OnInitializeFailed InitializationFailureReason:" + error + " " + message);
	}

	public PurchaseProcessingResult ProcessPurchase(PurchaseEventArgs e)
	{
		if (IsInitialized)
		{
			if (e.purchasedProduct == null)
			{
				PopupUI.ShowToast("Attempted to process purchase with unknown product. Ignoring");
				return PurchaseProcessingResult.Complete;
			}
			if (string.IsNullOrEmpty(e.purchasedProduct.receipt))
			{
				PopupUI.ShowToast("Attempted to process purchase with no receipt: Ignoring");
				return PurchaseProcessingResult.Complete;
			}
			Debug.Log("Processing transaction: " + e.purchasedProduct.transactionID);
			GooglePurchase googlePurchase = GooglePurchase.FromJson(e.purchasedProduct.receipt);
			ValidateGooglePlayPurchaseRequest request = new ValidateGooglePlayPurchaseRequest();
			request.CurrencyCode = e.purchasedProduct.metadata.isoCurrencyCode;
			request.PurchasePrice = (uint)(e.purchasedProduct.metadata.localizedPrice * 100m);
			request.ReceiptJson = googlePurchase.PayloadData.json;
			request.Signature = googlePurchase.PayloadData.signature;
			PlayFabClientAPI.ValidateGooglePlayPurchase(request, delegate
			{
				Debug.Log("Validation successful!");
			}, delegate(PlayFabError error)
			{
				Debug.Log("Validation failed: " + error.GenerateErrorReport());
			});
		}
		return PurchaseProcessingResult.Complete;
	}

	public void OnPurchaseFailed(Product product, PurchaseFailureReason failureReason)
	{
		PopupUI.ShowToast(string.Format("OnPurchaseFailed: FAIL. Product: '{0}', PurchaseFailureReason: {1}", product.definition.storeSpecificId, failureReason));
	}
}
