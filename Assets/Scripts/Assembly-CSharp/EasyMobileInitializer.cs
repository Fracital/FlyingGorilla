using EasyMobile;
using UnityEngine;

public class EasyMobileInitializer : MonoBehaviour
{
	private void Awake()
	{
		if (!RuntimeManager.IsInitialized())
		{
			RuntimeManager.Init();
		}
		InAppPurchasing.InitializePurchasing();
	}
}
