using UnityEngine;

public class MovePinbit : MonoBehaviour
{
	private Rigidbody rb;

	private Obstacle _obstacle;

	private float randomFloat;

	private void Start()
	{
		rb = GetComponent<Rigidbody>();
		_obstacle = GetComponent<Obstacle>();
		randomFloat = Random.Range(0f, 30f);
	}

	private void Update()
	{
		if (_obstacle.isCollided)
		{
			return;
		}
		rb.MovePosition(transform.parent.position + Vector3.up + Vector3.right * Mathf.Sin(Time.time + randomFloat) * 2.4f);
	}
}
