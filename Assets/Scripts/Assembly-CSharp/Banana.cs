using System.Linq;
using GR_InfiniCoin;
using MoreMountains.NiceVibrations;
using UnityEngine;

public class Banana : StageObject
{
	public static float MoneyBoostRate;

	public float gpCoef = 1f;

	public Renderer rdr;

	public BananaValue[] bananaValues;

	private void Start()
	{
		float pos = transform.position.z;
		if (bananaValues == null || bananaValues.Length == 0)
		{
			return;
		}
		// Tier is a pure function of Z: a static cursor leaked high endless-mode
		// tiers into later level runs and made the value unreproducible server side.
		int tier = 0;
		for (int i = 0; i < bananaValues.Length; i++)
		{
			if (bananaValues[i].appearPosition <= pos) tier = i;
		}
		BananaValue bananaValue = bananaValues[tier];
		if (rdr != null) rdr.material.SetColor("_BaseColor", bananaValue.color);
		gpCoef = bananaValue.bananaValue;
	}

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		InfiniCoin coin = GetCoinPower();
		PlayerController.OfThisScene.ChargeInvincibleEnergy(1f);
		// In a server-validated run the server settles the gold; crediting it here
		// banks a phantom balance the settlement wallet stomps back down.
		if (!GorillaEye.Active) Inventory.Gold.Earn(coin);
		GorillaEye.CountBanana(transform.position.z);
		BananaRushValue.CountPickup();
		EffectManager.ShowGetCoinEffect(transform.position, string.Format("+{0}G", coin));
		MMVibrationManager.Haptic(HapticTypes.MediumImpact);
		Object.Destroy(gameObject);
	}

	public InfiniCoin GetCoinPower()
	{
		return gpCoef * (MoneyBoostRate + 1f) * Inventory.BananaValue.Value;
	}
}
