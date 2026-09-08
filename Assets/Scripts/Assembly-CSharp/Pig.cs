using DG.Tweening;
using MoreMountains.NiceVibrations;
using UnityEngine;

public class Pig : StageObject
{
	public AudioClip pigSound;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		AudioManager.PlayOneShot(pigSound);
		Rigidbody component = GetComponent<Rigidbody>();
		GetComponent<Collider>().enabled = false;
		transform.parent = null;
		Object.Destroy(gameObject, 4f);
		Vector3 position = transform.position;
		component.DOMove(new Vector3(position.x * 10f, 30f, position.z + PlayerController.Speed * 4f + 60f), 3.8f);
		component.DORotate(new Vector3(2000f, 2000f, 2000f), 5f, RotateMode.FastBeyond360);
		MMVibrationManager.Haptic(HapticTypes.SoftImpact);
	}
}
