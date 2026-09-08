using DG.Tweening;
using UnityEngine;

public class Obstacle : StageObject
{
	public bool isCollided;

	public AudioClip collideSound;

	public AudioClip breakSound;

	public GameObject crashParticle;

	public float breakScore;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		if (isPlayerInvincible)
		{
			BreakThisObject();
		}
		else
		{
			KillPlayer();
		}
	}

	private void BreakThisObject()
	{
		isCollided = true;
		// GAMEPLAY CHANGE (no v3.10 counterpart): v3.10 serialized breakSound but never played it.
		if (breakSound != null)
		{
			AudioManager.PlayOneShot(breakSound);
		}
		Score.Earn(25f);
		UIManager.Instance.gamePlayView.gamePlayScoreText.ShakeScoreText();
		SmashThis();
		EffectManager.ShowBreakObstacleEffect(PlayerController.OfThisScene.transform.position);
	}

	private void SmashThis()
	{
		transform.parent = null;
		Object.Destroy(gameObject, 4f);
		Rigidbody rb = GetComponent<Rigidbody>();
		Vector3 position = transform.position;
		rb.DOMove(new Vector3(position.x * 10f, 60f, position.z + PlayerController.Speed * 4f + 120f), 3.8f);
		rb.DORotate(Vector3.zero, 5f, RotateMode.FastBeyond360);
	}

	private void KillPlayer()
	{
		isCollided = true;
		// GAMEPLAY CHANGE (no v3.10 counterpart): v3.10 serialized collideSound but never played it.
		if (collideSound != null)
		{
			AudioManager.PlayOneShot(collideSound);
		}
		GamePlayManager.Instance.GameOver();
		EffectManager.ShowGorillaDeadEffect(PlayerController.OfThisScene.transform.position + Vector3.forward);
	}

	private void CreateCrashParticle(Vector3 position)
	{
		Object.Destroy(Object.Instantiate(crashParticle, position, Quaternion.identity, CameraController.Instance.transform), 5f);
	}
}
