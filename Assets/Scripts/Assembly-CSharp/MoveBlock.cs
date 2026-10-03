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
			GorillaEye.NoteDiagnostic(string.Format("moveblock.disabled z={0:F3} state={1}",
				transform.position.z, GameController.CurrentState));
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
		GorillaEye.NoteDiagnostic(string.Format("moveblock.moved tick={0} blockZ={1:F3} playerZ={2:F3} fromX={3:F3} toX={4:F3}",
			GorillaEye.Tick, transform.position.z, player.transform.position.z,
			block.position.x, (block.up * 2f + transform.position).x));
	}
}
