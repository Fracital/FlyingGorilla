using System.Collections.Generic;
using System.Text;

// Client half of GorillaEye. Buffers one quantized input per simulation tick and
// encodes segments the same way server/internal/gorillaeye/inputs.go decodes them.
public static class GorillaEye
{
	public const int DefaultTickRate = 60;
	public const int DefaultSegmentTicks = 300;

	public static int TickRate { get; private set; } = DefaultTickRate;
	public static int SegmentTicks { get; private set; } = DefaultSegmentTicks;
	public static ulong Seed { get; private set; }
	public static string RunId { get; private set; }
	public static bool Active { get; private set; }

	// Ticks recorded since the last segment was cut.
	private static readonly List<sbyte> Buffer = new List<sbyte>(DefaultSegmentTicks);
	private static int _tick;
	private static int _nextSegment;
	private static FgRandom _rewardRandom;

	public static int BananasCollected { get; private set; }
	public static int DiamondsCollected { get; private set; }

	public static void CountBanana()
	{
		if (Active) BananasCollected++;
	}

	public static void CountDiamond()
	{
		if (Active) DiamondsCollected++;
	}

	// Bonus rolls draw from their own stream so they cannot shift level layout draws.
	public static FgRandom RewardRandom => _rewardRandom ?? (_rewardRandom = new FgRandom(Seed ^ 0x9E3779B97F4A7C15UL));

	public static int Tick => _tick;
	public static int NextSegment => _nextSegment;
	public static int BufferedTicks => Buffer.Count;

	// Begin records a server-issued challenge. Without one the recorder stays idle
	// and the client falls back to unvalidated local play.
	public static void Begin(string runId, ulong seed, int tickRate, int segmentTicks)
	{
		RunId = runId;
		Seed = seed;
		TickRate = tickRate > 0 ? tickRate : DefaultTickRate;
		SegmentTicks = segmentTicks > 0 ? segmentTicks : DefaultSegmentTicks;
		Buffer.Clear();
		_tick = 0;
		_nextSegment = 0;
		_rewardRandom = null;
		BananasCollected = 0;
		DiamondsCollected = 0;
		Active = true;
	}

	public static void Abandon()
	{
		Active = false;
		RunId = null;
		Buffer.Clear();
		_tick = 0;
		_nextSegment = 0;
		_rewardRandom = null;
	}

	// Quantize maps the lane axis to the int8 wire range used by the server.
	public static sbyte Quantize(float inputX)
	{
		float clamped = inputX < -1f ? -1f : (inputX > 1f ? 1f : inputX);
		int scaled = UnityEngine.Mathf.RoundToInt(clamped * 100f);
		if (scaled < -100) scaled = -100;
		if (scaled > 100) scaled = 100;
		return (sbyte)scaled;
	}

	// Record buffers one tick of input. Returns true when a full segment is ready.
	public static bool Record(float inputX)
	{
		if (!Active)
		{
			return false;
		}
		Buffer.Add(Quantize(inputX));
		_tick++;
		return Buffer.Count >= SegmentTicks;
	}

	// TakeSegment hands off the buffered ticks and clears them. The caller owns
	// submission and retry; the tick counter keeps advancing across segments.
	public static bool TakeSegment(out int index, out string encoded)
	{
		index = _nextSegment;
		encoded = null;
		if (!Active || Buffer.Count == 0)
		{
			return false;
		}
		// A frame hitch can catch up several ticks past SegmentTicks; the server rejects
		// any non-final segment that is not exactly that long, so keep the remainder.
		int take = Buffer.Count < SegmentTicks ? Buffer.Count : SegmentTicks;
		encoded = Encode(Buffer.GetRange(0, take));
		Buffer.RemoveRange(0, take);
		_nextSegment++;
		return true;
	}

	// Encode is run-length pairs of (count, value) in base64 without padding,
	// matching DecodeInputs on the server. Runs cap at 255 per pair.
	public static string Encode(List<sbyte> inputs)
	{
		var raw = new List<byte>(inputs.Count);
		for (int index = 0; index < inputs.Count;)
		{
			sbyte value = inputs[index];
			int count = 1;
			while (index + count < inputs.Count && inputs[index + count] == value && count < 255)
			{
				count++;
			}
			raw.Add((byte)count);
			raw.Add(unchecked((byte)value));
			index += count;
		}
		return Unpad(System.Convert.ToBase64String(raw.ToArray()));
	}

	private static string Unpad(string value)
	{
		int end = value.Length;
		while (end > 0 && value[end - 1] == '=')
		{
			end--;
		}
		return value.Substring(0, end);
	}

	// StateJson is the client's post-segment simulation state, compared field by
	// field against the server's own replay.
	public static string StateJson(float posX, float posZ, float speed, float score, int bananas, int diamonds, bool alive, bool cleared)
	{
		var json = new StringBuilder(160);
		json.Append("{\"tick\":").Append(_tick);
		json.Append(",\"pos_x\":").Append(Round(posX));
		json.Append(",\"pos_z\":").Append(Round(posZ));
		json.Append(",\"speed\":").Append(Round(speed));
		json.Append(",\"score\":").Append(Round(score));
		json.Append(",\"bananas\":").Append(bananas);
		json.Append(",\"diamonds\":").Append(diamonds);
		json.Append(",\"alive\":").Append(alive ? "true" : "false");
		json.Append(",\"cleared\":").Append(cleared ? "true" : "false").Append('}');
		return json.ToString();
	}

	private static string Round(float value)
	{
		return value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
	}
}
