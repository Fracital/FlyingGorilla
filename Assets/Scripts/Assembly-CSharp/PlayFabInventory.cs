using System;
using System.Collections.Generic;
using System.Linq;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.Events;

public class PlayFabInventory
{
	// OFFLINE SHIM: v3.10 left these null until a PlayFab callback populated them. Scene
	// OFFLINE SHIM: load reads them first (InventoryView.Start -> CardCell -> Inventory),
	// OFFLINE SHIM: so offline they were null and every LINQ call threw ArgumentNullException.
	// OFFLINE SHIM: Empty lists give the same observable result as "no items" without throwing.
	public static List<CatalogItem> Catalog = new List<CatalogItem>();

	public static List<ItemInstance> PlayFabItemList = new List<ItemInstance>();

	public static UnityEvent OnInventoryUpdated = new UnityEvent();

	public static void UpdateInventory(Action<GetUserInventoryResult> resultCallback, Action<PlayFabError> errorCallback)
	{
		// OFFLINE SHIM: offline the callbacks never fired, leaving callers waiting.
		if (!PlayFabClientAPI.IsClientLoggedIn())
		{
			OfflineBackend.Warn("PlayFab:GetUserInventory", "inventory stays empty");
			if (PlayFabItemList == null)
			{
				PlayFabItemList = new List<ItemInstance>();
			}
			OnInventoryUpdated.Invoke();
			return;
		}
		GetUserInventoryRequest request = new GetUserInventoryRequest();
		PlayFabClientAPI.GetUserInventory(request, delegate(GetUserInventoryResult result)
		{
			PlayFabItemList = result.Inventory;
			Debug.Log(PlayFabItemList);
			resultCallback(result);
			OnInventoryUpdated.Invoke();
		}, delegate(PlayFabError error)
		{
			errorCallback(error);
		});
	}

	public static void ConsumeItem(string itemInstanceId, Action<ConsumeItemResult> successCallback, Action<PlayFabError> errorCallback)
	{
		// OFFLINE SHIM: offline, report failure instead of silently doing nothing so callers
		// OFFLINE SHIM: do not credit an item that was never consumed server-side.
		if (!PlayFabClientAPI.IsClientLoggedIn())
		{
			OfflineBackend.Warn("PlayFab:ConsumeItem", "consume rejected while offline");
			if (errorCallback != null)
			{
				errorCallback(new PlayFabError());
			}
			return;
		}
		ConsumeItemRequest request = new ConsumeItemRequest();
		request.ItemInstanceId = itemInstanceId;
		request.ConsumeCount = 1;
		PlayFabClientAPI.ConsumeItem(request, delegate(ConsumeItemResult result)
		{
			successCallback(result);
			UpdateInventory(delegate
			{
			}, delegate
			{
			});
		}, delegate(PlayFabError error)
		{
			ErrorHandler(error);
			errorCallback(error);
		});
	}

	public static void OpenContainer(string itemInstanceId, Action<UnlockContainerItemResult> successCallback, Action<PlayFabError> errorCallback)
	{
		// OFFLINE SHIM: offline, report failure rather than hanging the card-open flow.
		if (!PlayFabClientAPI.IsClientLoggedIn())
		{
			OfflineBackend.Warn("PlayFab:OpenContainer", "container open rejected while offline");
			if (errorCallback != null)
			{
				errorCallback(new PlayFabError());
			}
			return;
		}
		UnlockContainerInstanceRequest request = new UnlockContainerInstanceRequest();
		request.ContainerItemInstanceId = itemInstanceId;
		PlayFabClientAPI.UnlockContainerInstance(request, delegate(UnlockContainerItemResult result)
		{
			successCallback(result);
			UpdateInventory(delegate
			{
			}, delegate
			{
			});
		}, delegate(PlayFabError error)
		{
			ErrorHandler(error);
			errorCallback(error);
		});
	}

	public static void UpdateCatalog()
	{
		// OFFLINE SHIM: offline Catalog stayed null, and every consumer of it dereferenced.
		if (!PlayFabClientAPI.IsClientLoggedIn())
		{
			OfflineBackend.Warn("PlayFab:GetCatalogItems", "empty catalog, IAP disabled");
			Catalog = new List<CatalogItem>();
			return;
		}
		GetCatalogItemsRequest request = new GetCatalogItemsRequest();
		PlayFabClientAPI.GetCatalogItems(request, delegate(GetCatalogItemsResult result)
		{
			Catalog = result.Catalog;
			PlayFabUnityIap.InitializeUnityIAPWithPlayFabCatalog(Catalog);
		}, delegate(PlayFabError error)
		{
			Debug.LogError(error.GenerateErrorReport());
		});
	}

	private static void SuccessHandler(ConsumeItemResult result)
	{
	}

	private static void ErrorHandler(PlayFabError error)
	{
		Debug.LogError(error.ErrorMessage);
	}

	public static bool IsInPreFabInventory(string cardId)
	{
		return PlayFabItemList?.Any((ItemInstance x) => x.ItemId == cardId) ?? false;
	}

	public static int GetItemCount(string cardId)
	{
		if (!IsInPreFabInventory(cardId))
		{
			return 0;
		}
		return PlayFabItemList?.First((ItemInstance x) => x.ItemId == cardId)?.RemainingUses ?? 1;
	}
}
