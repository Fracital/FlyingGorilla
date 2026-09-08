using MoreMountains.NiceVibrations;
using UnityEngine;

public class KskRing : StageObject
{
	public AudioClip speedUpSound;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		PlayerController ofThisScene = PlayerController.OfThisScene;
		transform.GetChild(0).gameObject.SetActive(false);
		AudioManager.PlayOneShot(speedUpSound);
		ofThisScene.Accelerate(8f);
		CameraController.Instance.speedParticle.Emit(20);
		MMVibrationManager.Haptic(HapticTypes.MediumImpact);
		Object.Destroy(gameObject);
	}
}
