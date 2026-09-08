using UnityEngine;

public abstract class StageObject : MonoBehaviour
{
	private bool hasCollided;

	public void Collide(bool isPlayerInvincible = false)
	{
		if (!hasCollided)
		{
			hasCollided = true;
			OnCollideWithPlayer(isPlayerInvincible);
		}
	}

	public abstract void OnCollideWithPlayer(bool isPlayerInvincible = false);
}
