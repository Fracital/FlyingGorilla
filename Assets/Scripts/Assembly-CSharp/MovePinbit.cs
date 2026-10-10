using System;
using UnityEngine;

public class MovePinbit : MonoBehaviour
{
	private Rigidbody rb;

	private Obstacle _obstacle;

	private float phase;

	private void Start()
	{
		rb = GetComponent<Rigidbody>();
		_obstacle = GetComponent<Obstacle>();
		phase = GorillaEye.Active ? PinbitPhase(GorillaEye.Seed, transform.parent.position.z) : UnityEngine.Random.Range(0f, 30f);
	}

	private void Update()
	{
		if (_obstacle.isCollided)
		{
			return;
		}
		// Unranked play has no run tick, so it keeps the wall-clock swing.
		float clock = GorillaEye.Active ? GorillaEye.Tick / (float)GorillaEye.TickRate : Time.time;
		float sway = Mathf.Sin(clock + phase) * 2.4f;
		rb.MovePosition(transform.parent.position + Vector3.up + Vector3.right * sway);
	}

	// Mirrors pinbitPhase in server/internal/sim/sim.go; both must agree bit-for-bit.
	public static float PinbitPhase(ulong seed, float posZ)
	{
		ulong mixed = seed ^ ((ulong)(uint)BitConverter.SingleToInt32Bits(posZ) * 0x9E3779B97F4A7C15UL);
		mixed ^= mixed >> 33;
		mixed *= 0xff51afd7ed558ccdUL;
		mixed ^= mixed >> 33;
		return (float)(mixed % 10000UL) / 10000f * 2f * Mathf.PI;
	}
}
