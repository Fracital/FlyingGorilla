using UnityEngine;
using UnityEngine.UI;

public class RemoveAdsButton : MonoBehaviour
{
	private void OnEnable()
	{
		// The remove-ads IAP is retired; the button stays in the scene but never shows.
		gameObject.SetActive(false);
	}

	public void PurchaseRemoveAds()
	{
		PlayFabUnityIap.PurchaseProductID("jp.pinbit.flygorilla.remove_ads_pf");
	}
}
