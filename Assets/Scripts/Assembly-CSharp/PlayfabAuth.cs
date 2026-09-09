using System;
using System.Linq;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.Events;

public class PlayfabAuth : MonoBehaviour
{
	public static string SessionTicket;

	public static string DisplayName;

	public GetPlayerCombinedInfoRequestParams infoRequestPrams;

	private static GetPlayerCombinedInfoRequestParams _infoRequestParams;

	public UnityEvent onLoginSuccess;

	public static bool IsLoggedIn()
	{
		return !string.IsNullOrEmpty(SessionTicket);
	}

	private void Start()
	{
		_infoRequestParams = infoRequestPrams;
		Login(delegate
		{
			onLoginSuccess.Invoke();
		}, delegate
		{
			PopupUI.ShowToast("Login Failed");
		});
	}

	public static void Login(Action<LoginResult> successCallback, Action<PlayFabError> errorCallback)
	{
		SessionTicket = null;
		DisplayName = Settings.PlayerName;
		if (PlayFabInventory.PlayFabItemList == null) PlayFabInventory.PlayFabItemList = new System.Collections.Generic.List<ItemInstance>();
		if (PlayFabInventory.Catalog == null) PlayFabInventory.Catalog = new System.Collections.Generic.List<CatalogItem>();
		RankedApi.Instance.Connect(delegate(string failure)
		{
			if (failure != null)
			{
				OfflineBackend.MarkPlayFabOffline(failure);
				errorCallback?.Invoke(new PlayFabError { ErrorMessage = failure });
				return;
			}
			RankedApi.Player player = RankedApi.Instance.CurrentPlayer;
			// Compatibility marker only; bearer credentials remain private to RankedApi.
			SessionTicket = player.id;
			DisplayName = player.display_name;
			Inventory.PlayerRank = player.player_rank;
			OfflineBackend.MarkPlayFabOnline();
			PlayFabInventory.UpdateInventory(null, error => Debug.LogWarning("Inventory refresh failed; cached inventory retained. " + error.ErrorMessage));
			successCallback?.Invoke(new LoginResult { PlayFabId = player.id, SessionTicket = SessionTicket });
		});
	}

	public static void UpdateUserName(string name)
	{
		Settings.PlayerName = name;
		Settings.FinishSetting();
		DisplayName = name;
		RankedApi.Instance.UpdateName(delegate(string failure)
		{
			if (failure != null) PopupUI.ShowToast("Name saved locally; ranked name sync failed");
		});
	}

	private static void SuccessHandler(LoginResult result)
	{
		SessionTicket = result?.SessionTicket;
		DisplayName = result?.InfoResultPayload?.AccountInfo?.TitleInfo?.DisplayName;
		Inventory.PlayerRank = result?.InfoResultPayload?.PlayerStatistics?.FirstOrDefault((StatisticValue x) => x.StatisticName == "PlayerRank")?.Value ?? 0;
		// OFFLINE SHIM: a null payload would re-null the list and reintroduce the NRE.
		PlayFabInventory.PlayFabItemList = result?.InfoResultPayload?.UserInventory ?? PlayFabInventory.PlayFabItemList;
		// OFFLINE SHIM: login succeeded, so clear any earlier offline latch.
		OfflineBackend.MarkPlayFabOnline();
		PlayFabInventory.UpdateCatalog();
		if (result.NewlyCreated)
		{
			FirebaseAnalyticsManager.Instance.AccountCreated();
		}
	}

	private static void ErrorHandler(PlayFabError error)
	{
		Debug.Log("Not logged in: " + error.GenerateErrorReport());
		// OFFLINE SHIM: latch offline state so dependent systems degrade instead of retrying.
		OfflineBackend.MarkPlayFabOffline(error.GenerateErrorReport());
		// OFFLINE SHIM: guarantee a usable inventory/catalog so card and shop UI can render.
		if (PlayFabInventory.PlayFabItemList == null)
		{
			PlayFabInventory.PlayFabItemList = new System.Collections.Generic.List<ItemInstance>();
		}
		if (PlayFabInventory.Catalog == null)
		{
			PlayFabInventory.Catalog = new System.Collections.Generic.List<CatalogItem>();
		}
	}
}
