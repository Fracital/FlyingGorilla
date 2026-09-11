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

	private static int _currentBanana;

	private void Start()
	{
		float pos = transform.position.z;
		// Unguarded index: throws once _currentBanana reaches the last entry (v3.10 bug).
		if (bananaValues[_currentBanana + 1].appearPosition <= pos)
		{
			_currentBanana++;
		}
		BananaValue bananaValue = bananaValues.Last((BananaValue v) => v.appearPosition <= pos);
		rdr.material.SetColor("_BaseColor", bananaValue.color);
		gpCoef = bananaValue.bananaValue;
	}

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		InfiniCoin coin = GetCoinPower();
		PlayerController.OfThisScene.ChargeInvincibleEnergy(1f);
		Inventory.Gold.Earn(coin);
		GorillaEye.CountBanana();
		EffectManager.ShowGetCoinEffect(transform.position, string.Format("+{0}G", coin));
		MMVibrationManager.Haptic(HapticTypes.MediumImpact);
		Object.Destroy(gameObject);
	}

	public InfiniCoin GetCoinPower()
	{
		return gpCoef * (MoneyBoostRate + 1f) * Inventory.BananaValue.Value;
	}
}
