using UnityEngine;

public class CameraShake : MonoBehaviour
{
	public float shakeTimer;

	public float shakeAmount;

	public static CameraShake myCameraShake;

	private Vector3 startPos;

	private void Awake()
	{
		myCameraShake = this;
		startPos = transform.position;
	}

	private void Update()
	{
		if (shakeTimer < 0f)
		{
			transform.position = startPos;
			return;
		}
		Vector2 offset = Random.insideUnitCircle;
		// v3.10 bug: the 0.3f damping is applied to X only, so vertical shake is 3.3x stronger
		transform.position = new Vector3(transform.position.x + offset.x * shakeAmount * 0.3f, transform.position.y + offset.y * shakeAmount, transform.position.z);
		shakeTimer -= Time.deltaTime;
	}

	public void ShakeCamera(float shakePwr, float shakeDur)
	{
		shakeTimer = shakeDur;
		shakeAmount = shakePwr;
	}
}
