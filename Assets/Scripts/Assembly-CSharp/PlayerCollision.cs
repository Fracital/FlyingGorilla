using UnityEngine;

public class PlayerCollision : MonoBehaviour
{
	private bool isInvincible;

	private void OnTriggerStay(Collider other)
	{
		if (GamePlayManager.CurrentState == GameState.PlayingEndless || GamePlayManager.CurrentState == GameState.PlayingLevelMode)
		{
			StageObject stageObject = other.gameObject.GetComponent<StageObject>();
			if (stageObject != null)
			{
				stageObject.Collide(isInvincible);
			}
		}
	}

	public bool IsInvincible()
	{
		return isInvincible;
	}

	public void SetInvincible(bool value)
	{
		isInvincible = value;
	}
}
