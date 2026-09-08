using UnityEngine;
using UnityEngine.UI;

public class RemoveAdsButton : MonoBehaviour
{
	private void OnEnable()
	{
		if (RemoveAds.IsHaving())
		{
			GetComponent<Button>().interactable = false;
		}
	}

	public void PurchaseRemoveAds()
	{
		PlayFabUnityIap.PurchaseProductID("jp.pinbit.flygorilla.remove_ads_pf");
	}
}
