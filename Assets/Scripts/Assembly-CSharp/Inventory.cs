using System.Linq;
using GR_InfiniCoin;
using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

public class Inventory
{
	public static Currency Gold;

	public static Currency Diamond;

	public static Currency BananaValue;

	public static int LotteryMachineLevelMax;

	public static int PlayerRank;

	static Inventory()
	{
		PlayerRank = -1;
		Gold = new Currency("TotalGP", 0f);
		Diamond = new Currency("EggCount", 5f);
		LotteryMachineLevelMax = PlayerPrefs.GetInt("LotteryMachineLevelMax");
		// The banana multiplier is server-owned. Seed neutral and let ApplyWallet
		// set the real value; the legacy "CoinValue" key prices pickups with a
		// value the server never recorded and will not pay against.
		BananaValue = new Currency("BananaValue", 1f);
		// op_LessThanOrEqual forwards to strict <, so an exactly-zero balance is never clamped.
		if (BananaValue.Value <= 0)
		{
			BananaValue.Value = new InfiniCoin(1);
		}
	}

	public static string GetCardCountText(string cardId)
	{
		if (cardId == "jp.pinbit.flygorilla.remove_ads_pf")
		{
			return "";
		}
		if (cardId == "lottery_machine_tier")
		{
			return LotteryMachineLevelMax.ToString();
		}
		if (cardId == "banana_value")
		{
			return BananaValue.Value.ToString();
		}
		if (cardId.Length == 0)
		{
			return "";
		}
		// OFFLINE SHIM: null-safe: the list is read during scene load before any callback fires.
		if (PlayFabInventory.PlayFabItemList == null || PlayFabInventory.PlayFabItemList.All((ItemInstance x) => x.ItemId != cardId))
		{
			return "0";
		}
		return string.Format("{0}", PlayFabInventory.PlayFabItemList.First((ItemInstance x) => x.ItemId == cardId).RemainingUses.GetValueOrDefault());
	}

	public static int GetCardCount(string cardId)
	{
		if (cardId == "lottery_machine_tier")
		{
			return LotteryMachineLevelMax;
		}
		if (cardId == "banana_value")
		{
			return (BananaValue.Value > 0) ? 1 : 0;
		}
		if (cardId.Length == 0)
		{
			return 0;
		}
		return PlayFabInventory.GetItemCount(cardId);
	}

	public static void LotteryMachineLevelMaxUpToX(int x)
	{
		if (LotteryMachineLevelMax < x)
		{
			LotteryMachineLevelMax = x;
			PlayerPrefs.SetInt("LotteryMachineLevelMax", x);
			RankedApi.Instance.SubmitSlotProgress(x, failure =>
			{
				if (!string.IsNullOrEmpty(failure)) PopupUI.ShowToast("Casino progress failed: " + failure);
			});
			if (x >= 26)
			{
				PopupUI.ShowPopup("おめでとう？", "上限に達しました。あなたは飛べゴリラの王です。You reached the limit.", new string[1] { "OK" });
			}
		}
	}

	public static void ConsumeCard(CardData cardData)
	{
		// OFFLINE SHIM: v3.10 used .First(), which throws InvalidOperationException on an empty
		// OFFLINE SHIM: sequence, so offline any card tap crashed before reaching PlayFab.
		if (cardData == null || string.IsNullOrEmpty(cardData.cardId)) return;
		bool knownConsumable = cardData.cardId == "gold_x2" || cardData.cardId == "diamond_x2";
		bool knownContainer = cardData.cardId == "chest_0";
		ItemInstance itemInstance = PlayFabInventory.PlayFabItemList?.FirstOrDefault((ItemInstance x) => x.ItemId == cardData.cardId && x.RemainingUses.GetValueOrDefault() > 0);
		CatalogItem catalogItem = PlayFabInventory.Catalog?.FirstOrDefault((CatalogItem x) => x.ItemId == cardData.cardId);
		if (itemInstance == null)
		{
			const string message = "You do not own this item, or it has already been used.";
			OfflineBackend.Warn("PlayFab:ConsumeCard", message);
			PopupUI.ShowToast(message);
			return;
		}
		if (catalogItem == null && !knownConsumable && !knownContainer)
		{
			const string message = "This item cannot be used because its catalog entry is unavailable.";
			OfflineBackend.Warn("PlayFab:ConsumeCard", message);
			PopupUI.ShowToast(message);
			return;
		}
		string itemInstanceId = itemInstance.ItemInstanceId;
		if (knownContainer || (catalogItem != null && catalogItem.Container != null))
		{
			PlayFabInventory.OpenContainer(itemInstanceId, delegate(UnlockContainerItemResult result)
			{
				ContainerOpenSuccess(result);
			}, ReportCardError);
		}
		else
		{
			PlayFabInventory.ConsumeItem(itemInstanceId, delegate
			{
				// The v2 consume response already contains the atomically doubled wallet.
			}, ReportCardError);
		}
	}

	private static void ReportCardError(PlayFab.PlayFabError error)
	{
		string message = string.IsNullOrEmpty(error?.ErrorMessage)
			? "Chest opening failed. The chest was not consumed; please try again."
			: error.ErrorMessage;
		OfflineBackend.Warn("PlayFab:CardOperation", message);
		PopupUI.ShowToast(message);
	}

	private static void ContainerOpenSuccess(UnlockContainerItemResult result)
	{
		string itemId = result.GrantedItems[0].ItemId;
		LocalizedStringTable stringTable = new LocalizedStringTable();
		stringTable.TableReference = "New Table";
		// PLATFORM SHIM: GetTable() calls WaitForCompletion, which WebGL forbids.
		StringTable table = LocalizationSafe.GetTable(stringTable);
		CardDescriptionPopup popup = CardDescriptionPopup.Instance;
		// v3.10 bug: the localized "you_got" string is fetched then discarded, so Show() always uses the default empty title.
		if (table != null)
		{
			table.GetEntry("you_got").GetLocalizedString();
		}
		if (!popup)
		{
			OfflineBackend.Warn("Inventory:ContainerOpen", "CardDescriptionPopup is missing; granted " + itemId);
			return;
		}
		popup.Show(itemId);
	}
}
