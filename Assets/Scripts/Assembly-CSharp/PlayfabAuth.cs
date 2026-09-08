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
		LoginWithAndroidDeviceIDRequest request = new LoginWithAndroidDeviceIDRequest();
		request.AndroidDeviceId = SystemInfo.deviceUniqueIdentifier;
		request.CreateAccount = true;
		request.InfoRequestParameters = _infoRequestParams;
		PlayFabClientAPI.LoginWithAndroidDeviceID(request, delegate(LoginResult result)
		{
			SuccessHandler(result);
			successCallback(result);
		}, delegate(PlayFabError error)
		{
			ErrorHandler(error);
			errorCallback(error);
		});
	}

	public static void UpdateUserName(string name)
	{
		UpdateUserTitleDisplayNameRequest request = new UpdateUserTitleDisplayNameRequest();
		request.DisplayName = name;
		PlayFabClientAPI.UpdateUserTitleDisplayName(request, delegate
		{
		}, ErrorHandler);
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
