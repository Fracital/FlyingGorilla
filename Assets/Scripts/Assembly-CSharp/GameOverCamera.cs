using UnityEngine;

public class GameOverCamera : MonoBehaviour
{
	private PlayerController player;

	private Camera cam;

	private bool followRagdoll;

	private void Start()
	{
		GamePlayManager.OnGameOver.AddListener(OnGameOver);
		cam = GetComponent<Camera>();
		cam.enabled = false;
	}

	private void OnDisable()
	{
		GamePlayManager.OnGameOver.RemoveListener(OnGameOver);
	}

	private void OnGameOver()
	{
		player = PlayerController.OfThisScene;
		cam.enabled = true;
		followRagdoll = true;
	}

	private void LateUpdate()
	{
		if (!followRagdoll)
		{
			return;
		}
		Vector3 target = Vector3.zero;
		if (player.ragdoll)
		{
			target = player.ragdoll.pelvis.position;
		}
		// v3.10: with no ragdoll the target stays Vector3.zero, so the camera snaps to the world origin.
		transform.position = target + new Vector3(0f, 2f, -2f);
	}
}
