using MoreMountains.NiceVibrations;
using UnityEngine;

public class GorillaBall : StageObject
{
	public AudioClip getFeatherSound;

	public int exp = 1;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		EffectManager.ShowGetCoinEffect(transform.position, "");
		transform.GetChild(0).gameObject.SetActive(false);
		AudioManager.PlayOneShot(getFeatherSound);
		GorillaData selectedCharacterData = GorillaSkinManager.SelectedCharacterData;
		selectedCharacterData.EarnCandy(exp);
		UIManager.Instance.expGroup.ShowExpAndHide(selectedCharacterData.Level, selectedCharacterData.Candy - exp, selectedCharacterData.Candy, selectedCharacterData.LevelUpCandyCost());
		MMVibrationManager.Haptic(HapticTypes.MediumImpact);
		Object.Destroy(gameObject);
	}
}
