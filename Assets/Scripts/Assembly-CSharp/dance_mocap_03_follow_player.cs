using UnityEngine;

public class dance_mocap_03_follow_player : MonoBehaviour
{
	public GameObject Player;

	public float cameraHeight;

	public float cameraDistance;

	private void Update()
	{
		Vector3 playerPos = Player.transform.position;
		// v3.10: leftover debug logging, every frame
		Debug.Log(playerPos.x);
		transform.position = new Vector3(playerPos.x + cameraDistance, cameraHeight, playerPos.z);
	}
}
