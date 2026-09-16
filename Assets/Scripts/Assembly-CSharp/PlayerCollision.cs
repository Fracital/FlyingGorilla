using UnityEngine;

public class PlayerCollision : MonoBehaviour
{
	private const float MiddleLaneThreshold = 0.6f;

	// From the middle lane, sweep far enough to include bananas centred at x = -2 and 2.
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
		bool playing = GamePlayManager.CurrentState == GameState.PlayingLevelMode ||
			GamePlayManager.CurrentState == GameState.PlayingEndless;
		PlayerController player = PlayerController.OfThisScene;
		if (!playing || player == null || Mathf.Abs(player.SimX) > MiddleLaneThreshold)
		{
			return;
		}
		// Keep the sweep centred on the middle lane as the gorilla banks within it.
		Vector3 center = new Vector3(0f, player.transform.position.y, player.SimZ);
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
