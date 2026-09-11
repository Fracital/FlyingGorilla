using GR_InfiniCoin;
using MoreMountains.NiceVibrations;
using UnityEngine;

public class Diamond : StageObject
{
	public AudioClip getFeatherSound;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		EffectManager.ShowGetCoinEffect(transform.position, "");
		transform.GetChild(0).gameObject.SetActive(false);
		Inventory.Diamond.Earn(1);
		GorillaEye.CountDiamond();
		AudioManager.PlayOneShot(getFeatherSound);
		MMVibrationManager.Haptic(HapticTypes.MediumImpact);
		Object.Destroy(gameObject);
	}
}
