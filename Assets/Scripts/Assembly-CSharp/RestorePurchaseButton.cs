using EasyMobile;
using UnityEngine;

public class RestorePurchaseButton : MonoBehaviour
{
	private void OnEnable()
	{
		InAppPurchasing.RestoreCompleted += RestoreCompletedHandler;
		InAppPurchasing.RestoreFailed += RestoreFailedHandler;
	}

	private void OnDisable()
	{
		InAppPurchasing.RestoreCompleted -= RestoreCompletedHandler;
		InAppPurchasing.RestoreFailed -= RestoreFailedHandler;
	}

	private void RestoreCompletedHandler()
	{
		if (InAppPurchasing.IsProductOwned("Remove Ads"))
		{
			GorillaCrown.Instance.SetCrown();
			AdController.ShowAdPoint = 8000000f;
			PlayerPrefs.SetInt("RemoveAdsEnabled", 1);
		}
		else
		{
			PlayerPrefs.SetInt("RemoveAdsEnabled", 0);
		}
	}

	private void RestoreFailedHandler()
	{
		Debug.Log("The purchase restoration has failed.");
	}

	public void RestorePurchases()
	{
		InAppPurchasing.RestorePurchases();
	}
}
