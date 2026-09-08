using UnityEngine;

public class RemoveAds : MonoBehaviour
{
	public static bool IsHaving()
	{
		if (PlayFabInventory.GetItemCount("jp.pinbit.flygorilla.remove_ads_pf") <= 0 && PlayerPrefs.GetInt("RemoveAdsEnabled", 0) < 1)
		{
			return false;
		}
		// v3.10 writes 3000000f here while RestorePurchaseButton.RestoreCompletedHandler writes 8000000f; inconsistency preserved.
		AdController.ShowAdPoint = 3000000f;
		return true;
	}
}
