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

	internal static void ApplyInventorySnapshot(RankedApi.InventoryItem[] items)
	{
		PlayFabItemList = items.Select(item => new ItemInstance { ItemId = item.item_id, ItemInstanceId = item.instance_id, RemainingUses = item.remaining_uses }).ToList();
	}

	public static void UpdateInventory(Action<GetUserInventoryResult> resultCallback, Action<PlayFabError> errorCallback)
	{
		RankedApi.Instance.GetInventory((items, failure) =>
		{
			if (failure != null) { errorCallback?.Invoke(new PlayFabError { ErrorMessage = failure }); return; }
			ApplyInventorySnapshot(items);
			resultCallback?.Invoke(new GetUserInventoryResult { Inventory = PlayFabItemList });
			OnInventoryUpdated.Invoke();
		});
	}

	public static void ConsumeItem(string itemInstanceId, Action<ConsumeItemResult> successCallback, Action<PlayFabError> errorCallback)
	{
		RankedApi.Instance.ConsumeItem(itemInstanceId, (item, failure) =>
		{
			if (failure != null) { errorCallback?.Invoke(new PlayFabError { ErrorMessage = failure }); return; }
			var cached = PlayFabItemList.FirstOrDefault(value => value.ItemInstanceId == item.instance_id);
			if (cached != null) cached.RemainingUses = item.remaining_uses;
			successCallback?.Invoke(new ConsumeItemResult { ItemInstanceId = item.instance_id, RemainingUses = item.remaining_uses });
			UpdateInventory(null, errorCallback);
		});
	}

	public static void OpenContainer(string itemInstanceId, Action<UnlockContainerItemResult> successCallback, Action<PlayFabError> errorCallback)
	{
		OpenContainer(itemInstanceId, "", successCallback, errorCallback);
	}

	public static void OpenContainer(string itemInstanceId, string keyInstanceId, Action<UnlockContainerItemResult> successCallback, Action<PlayFabError> errorCallback)
	{
		RankedApi.Instance.OpenContainer(itemInstanceId, keyInstanceId, (reply, failure) =>
		{
			if (failure != null) { errorCallback?.Invoke(new PlayFabError { ErrorMessage = failure }); return; }
			PlayFabItemList = reply.inventory.Select(item => new ItemInstance { ItemId = item.item_id, ItemInstanceId = item.instance_id, RemainingUses = item.remaining_uses }).ToList();
			successCallback?.Invoke(new UnlockContainerItemResult
			{
				UnlockedItemInstanceId = reply.container.instance_id,
				UnlockedWithItemInstanceId = reply.key?.instance_id,
				GrantedItems = reply.granted_items.Select(item => new ItemInstance { ItemId = item.item_id, ItemInstanceId = item.instance_id, RemainingUses = item.remaining_uses }).ToList(),
				VirtualCurrency = new Dictionary<string, uint>()
			});
			OnInventoryUpdated.Invoke();
			UpdateInventory(null, errorCallback);
		});
	}

	public static void UpdateCatalog()
	{
		RankedApi.Instance.UnavailableFeature("/catalog", false, failure => OfflineBackend.Warn("Catalog", failure));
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
