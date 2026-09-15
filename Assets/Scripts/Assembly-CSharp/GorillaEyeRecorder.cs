using System;
using System.Collections.Generic;
using UnityEngine;

// Cuts recorded ticks into segments and hands them to the transport. Runs late so
// the simulation has already advanced this frame.
[DefaultExecutionOrder(200)]
public class GorillaEyeRecorder : MonoBehaviour
{
	public static GorillaEyeRecorder Instance { get; private set; }

	// Set by the transport layer. Args: run id, segment index, encoded inputs,
	// client state JSON, final-segment flag.
	public static Action<string, int, string, string, bool> Submitter;

	private readonly List<string> _rejections = new List<string>();

	public IReadOnlyList<string> Rejections => _rejections;

	private void Awake()
	{
		Instance = this;
		if (Submitter == null)
		{
			Submitter = (runId, index, inputs, state, final) =>
				RankedApi.Instance.QueueSegment(runId, index, inputs, state, final);
		}
	}

	private void OnDestroy()
	{
		if (Instance == this)
		{
			Instance = null;
		}
	}

	private void LateUpdate()
	{
		if (!GorillaEye.Active || GorillaEye.BufferedTicks < GorillaEye.SegmentTicks)
		{
			return;
		}
		Flush(false);
	}

	// Flush sends whatever is buffered. Call with final: true at death or clear so
	// the short trailing segment still reaches the server.
	public void Flush(bool final)
	{
		if (!GorillaEye.Active)
		{
			return;
		}
		string runId = GorillaEye.RunId;
		if (!GorillaEye.TakeSegment(out int index, out string encoded))
		{
			if (final)
			{
				Submitter?.Invoke(runId, GorillaEye.NextSegment, string.Empty, BuildStateJson(true), true);
				// The run is settled once a final segment is sent; anything further is a 409.
				GorillaEye.Abandon();
			}
			return;
		}
		Submitter?.Invoke(runId, index, encoded, BuildStateJson(final), final);
		if (final) GorillaEye.Abandon();
	}

	// Reports a server verdict so the UI can react without the transport knowing about it.
	public void OnRejected(string reasonCode)
	{
		if (!string.IsNullOrEmpty(reasonCode))
		{
			_rejections.Add(reasonCode);
		}
	}

	private static string BuildStateJson(bool final)
	{
		PlayerController player = PlayerController.OfThisScene;
		float posX = player != null ? player.SimX : 0f;
		float posZ = player != null ? player.SimZ : 0f;
		bool alive = GamePlayManager.CurrentState != GameState.GameOver;
		bool cleared = final && GamePlayManager.CurrentState == GameState.LevelClear;
		return GorillaEye.StateJson(posX, posZ, PlayerController.Speed, Score.GetScore(), GorillaEye.BananasCollected, GorillaEye.DiamondsCollected, alive, cleared);
	}
}
