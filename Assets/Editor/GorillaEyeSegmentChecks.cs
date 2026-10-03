using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class GorillaEyeSegmentChecks
{
	[Serializable]
	private sealed class SerializedState
	{
		public int tick;
		public float pos_x;
		public float pos_z;
		public float speed;
		public bool invincible;
		public bool alive;
		public bool cleared;
	}

	private sealed class Submission
	{
		public int Index;
		public string Inputs;
		public SerializedState State;
		public bool Final;
		public string BananaPicks;
	}

	private static void Check(bool condition, string message)
	{
		if (!condition) throw new InvalidOperationException(message);
	}

	public static int RunSegmentChecks()
	{
		GorillaEye.Begin("segment-check", 1UL, 60, 300);
			Action<string, int, string, string, bool, string> previousSubmitter = GorillaEyeRecorder.Submitter;
		GameObject recorderHost = null;
		try
		{
			for (int tick = 1; tick <= 302; tick++)
			{
				GorillaEye.Record(tick * 0.001f, tick, tick * 2f, tick * 3f, tick * 4f, tick >= 250);
			}

			Check(GorillaEye.TakeSegment(out int firstIndex, out string firstInputs, out GorillaEye.SegmentState first),
				"first catch-up segment was not available");
			Check(firstIndex == 0, "first segment index was " + firstIndex);
			Check(!string.IsNullOrEmpty(firstInputs), "first segment inputs were empty");
			Check(first.Tick == 300, "first segment reported tick " + first.Tick + " instead of 300");
			Check(first.PosX == 300f && first.PosZ == 600f && first.Speed == 900f,
				"first segment used state beyond its input boundary");
			Check(first.Invincible, "first segment lost active invincibility state");
			Check(GorillaEye.BufferedTicks == 2, "first segment did not retain two catch-up ticks");

			Check(GorillaEye.TakeSegment(out int finalIndex, out string finalInputs, out GorillaEye.SegmentState final),
				"final catch-up segment was not available");
			Check(finalIndex == 1, "final segment index was " + finalIndex);
			Check(!string.IsNullOrEmpty(finalInputs), "final segment inputs were empty");
			Check(final.Tick == 302, "final segment reported tick " + final.Tick + " instead of 302");
			Check(final.PosX == 302f && final.PosZ == 604f && final.Speed == 906f,
				"final segment state did not match its last input");
			Check(GorillaEye.BufferedTicks == 0, "final segment left buffered ticks");

			Check(!GorillaEye.TakeSegment(out _, out _, out GorillaEye.SegmentState terminal),
				"empty terminal flush unexpectedly produced inputs");
			Check(terminal.Tick == 302 && terminal.PosZ == 604f,
				"empty terminal flush lost the last submitted boundary state");
			SerializedState cleared = JsonUtility.FromJson<SerializedState>(GorillaEye.StateJson(terminal, true, true));
			Check(cleared.tick == 302 && cleared.pos_z == 604f && cleared.alive && cleared.cleared,
				"clear flags shifted the terminal movement state");
			Check(cleared.invincible, "serialized state lost active invincibility");
			SerializedState dead = JsonUtility.FromJson<SerializedState>(GorillaEye.StateJson(terminal, false, false));
			Check(dead.tick == 302 && dead.pos_z == 604f && !dead.alive && !dead.cleared,
				"death flags shifted the terminal movement state");

			GorillaEye.Abandon();
			var submissions = new List<Submission>();
			GorillaEyeRecorder.Submitter = (runId, index, inputs, stateJson, final, picks) => submissions.Add(new Submission
			{
				Index = index,
				Inputs = inputs,
				State = JsonUtility.FromJson<SerializedState>(stateJson),
				Final = final,
				BananaPicks = picks,
			});
			recorderHost = new GameObject("GorillaEyeSegmentChecks");
			GorillaEyeRecorder recorder = recorderHost.AddComponent<GorillaEyeRecorder>();
			GorillaEye.Begin("terminal-flush-check", 2UL, 60, 300);
			for (int tick = 1; tick <= 302; tick++)
			{
				GorillaEye.Record(0f, tick, tick * 2f, tick * 3f, tick * 4f);
			}
			recorder.Flush(true);
			Check(submissions.Count == 2, "terminal catch-up flush submitted " + submissions.Count + " segments instead of 2");
			Check(submissions[0].Index == 0 && !submissions[0].Final && submissions[0].State.tick == 300,
				"terminal catch-up flush did not submit segment 0 as non-final at tick 300");
			Check(submissions[1].Index == 1 && submissions[1].Final && submissions[1].State.tick == 302,
				"terminal catch-up flush did not submit segment 1 as final at tick 302");
			Check(!string.IsNullOrEmpty(submissions[0].Inputs) && !string.IsNullOrEmpty(submissions[1].Inputs),
				"terminal catch-up flush dropped recorded inputs");
			Check(!GorillaEye.Active, "terminal catch-up flush left the run active");

			Debug.Log("GorillaEye segment checks passed: invincibility, catch-up, final, clear, and death state alignment.");
			return 22;
		}
		finally
		{
			GorillaEye.Abandon();
			GorillaEyeRecorder.Submitter = previousSubmitter;
			if (recorderHost != null) UnityEngine.Object.DestroyImmediate(recorderHost);
		}
	}

	[MenuItem("Tools/Flying Gorilla/Check GorillaEye Segments")]
	public static void RunAll()
	{
		Check(!EditorApplication.isPlaying, "run checks outside Play mode");
		RunSegmentChecks();
	}
}