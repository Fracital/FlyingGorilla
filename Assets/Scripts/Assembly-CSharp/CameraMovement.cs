using UnityEngine;

public class CameraMovement : MonoBehaviour
{
	private void Update()
	{
		// v3.10: realtimeSinceStartup is sampled three times per frame, so the orbit and the rotation drift out of phase.
		float num = Mathf.Sin(Time.realtimeSinceStartup * 0.25f);
		transform.position = new Vector3(Mathf.Cos(Time.realtimeSinceStartup * 0.25f) * 15f, num * 2f + 4f, num * 25f);
		transform.rotation = Quaternion.Euler(0f, Time.realtimeSinceStartup * -14.5f - 90f, 0f);
	}
}
