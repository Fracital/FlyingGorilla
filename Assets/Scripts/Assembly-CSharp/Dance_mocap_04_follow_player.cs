using UnityEngine;

public class Dance_mocap_04_follow_player : MonoBehaviour
{
	public GameObject player;

	public float cameraHeight;

	public float cameraDistance;

	private void Update()
	{
		Vector3 playerPos = player.transform.position;
		// v3.10: leftover debug logging, every frame
		Debug.Log(playerPos.x);
		transform.position = new Vector3(playerPos.x + cameraDistance, cameraHeight, playerPos.z);
	}
}
