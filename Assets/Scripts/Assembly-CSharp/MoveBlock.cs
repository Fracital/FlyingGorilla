using DG.Tweening;
using UnityEngine;

public class MoveBlock : MonoBehaviour
{
	public Transform block;

	private Transform player;

	private Rigidbody _blockRb;

	private bool _isMoved;

	private Obstacle _obstacle;

	private void Start()
	{
		if (GameController.CurrentState != MainState.InGame)
		{
			enabled = false;
			return;
		}
		player = PlayerController.OfThisScene.transform;
		_blockRb = block.GetComponent<Rigidbody>();
		_obstacle = block.GetComponent<Obstacle>();
	}

	private void Update()
	{
		if (_obstacle.isCollided || _isMoved)
		{
			return;
		}
		if (transform.position.z - player.transform.position.z >= 15f)
		{
			return;
		}
		_blockRb.DOMove(block.up * 2f + transform.position, 0.2f);
		_isMoved = true;
	}
}
