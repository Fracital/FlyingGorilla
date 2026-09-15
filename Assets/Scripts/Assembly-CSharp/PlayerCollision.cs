using UnityEngine;

public class PlayerCollision : MonoBehaviour
{
	// Banana Rush has no validated run, so pickups ignore the narrow server-matched hull
	// and sweep the whole lane width: standing anywhere collects all three rows.
	private static readonly Vector3 BananaRushPickupExtents = new Vector3(2.6f, 1.5f, 1.2f);

	// Sized for the whole lane sweep; a short buffer silently drops bananas behind
	// ground and background colliders.
	private static readonly Collider[] pickupHits = new Collider[256];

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

	private void Update()
	{
		if (GamePlayManager.StageLevel != -1 || GamePlayManager.CurrentState != GameState.PlayingLevelMode)
		{
			return;
		}
		// Centred on the lane, not the gorilla, so the reach does not shift when it moves.
		Vector3 center = new Vector3(0f, transform.position.y, transform.position.z);
		int count = Physics.OverlapBoxNonAlloc(center, BananaRushPickupExtents, pickupHits, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
		for (int i = 0; i < count; i++)
		{
			Collider hit = pickupHits[i];
			if (hit == null) continue;
			// The collider can sit on a mesh child, so the script is not always on it.
			Banana banana = hit.GetComponentInParent<Banana>();
			if (banana != null) banana.Collide(isInvincible);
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
