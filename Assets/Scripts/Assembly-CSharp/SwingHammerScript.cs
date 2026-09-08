using UnityEngine;

[DefaultExecutionOrder(1)]
public class SwingHammerScript : MonoBehaviour
{
	public float DirectionOnPlayer;

	public Transform hammer;

	private Transform player;

	private Rigidbody _rb;

	private Obstacle _obstacle;

	private void Start()
	{
		if (GameController.CurrentState != MainState.InGame)
		{
			enabled = false;
			return;
		}
		player = PlayerController.OfThisScene.transform;
		_rb = hammer.GetComponent<Rigidbody>();
		_obstacle = hammer.GetComponent<Obstacle>();
	}

	private void Update()
	{
		if (_obstacle.isCollided)
		{
			return;
		}
		float num = transform.position.z - player.transform.position.z;
		float num2 = Mathf.Sin((DirectionOnPlayer / 180f + (num * 0.05f + 0.5f)) * Mathf.PI);
		_rb.rotation = Quaternion.Euler(Vector3.forward * (num2 * 90f));
	}
}
