using UnityEngine;

public class NobiruScript : MonoBehaviour
{
	public Transform Nobiru;

	private Transform _thisTrans;

	private Transform _player;

	private Rigidbody _nobiruRb;

	private Vector3 _nobiruStartLocalPosition;

	private Obstacle _obstacle;

	private void Start()
	{
		if (GameController.CurrentState != MainState.InGame)
		{
			enabled = false;
			return;
		}
		_player = PlayerController.OfThisScene.transform;
		_thisTrans = transform;
		_nobiruRb = Nobiru.GetComponent<Rigidbody>();
		_obstacle = Nobiru.GetComponent<Obstacle>();
		_nobiruStartLocalPosition = Nobiru.localPosition;
	}

	private void FixedUpdate()
	{
		if (_obstacle.isCollided)
		{
			return;
		}
		float num = _thisTrans.position.z - _player.position.z;
		if (num < 15f)
		{
			float num2 = Mathf.Clamp(15f - Mathf.Abs(num), 0f, 4f);
			_nobiruRb.MovePosition(_thisTrans.position + _nobiruStartLocalPosition + Vector3.up * num2);
		}
		else if (num < 0f)
		{
			// v3.10 bug: dead branch - num cannot be both >= 15f and < 0f, so this never disables the script.
			enabled = false;
		}
	}
}
