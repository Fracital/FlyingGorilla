using System.Collections.Generic;
using System.Text;

// Client half of GorillaEye. Buffers one quantized input per simulation tick and
// encodes segments the same way server/internal/gorillaeye/inputs.go decodes them.
public static class GorillaEye
{
	public struct SegmentState
	{
		public int Tick;
		public float PosX;
		public float PosZ;
		public float Speed;
		public float Score;
		public int Bananas;
		public int Diamonds;
		public bool Invincible;
	}

	public const int DefaultTickRate = 60;
	public const int DefaultSegmentTicks = 300;

	public static int TickRate { get; private set; } = DefaultTickRate;
	public static int SegmentTicks { get; private set; } = DefaultSegmentTicks;
	public static ulong Seed { get; private set; }
	public static string RunId { get; private set; }
	public static bool Active { get; private set; }

	// Ticks recorded since the last segment was cut.
	private static readonly List<sbyte> Buffer = new List<sbyte>(DefaultSegmentTicks);
	private static readonly List<SegmentState> StateBuffer = new List<SegmentState>(DefaultSegmentTicks);
	private static int _tick;
	private static int _nextSegment;
	private static SegmentState _lastSubmittedState;
	private static FgRandom _rewardRandom;

	public static int BananasCollected { get; private set; }
	public static int DiamondsCollected { get; private set; }

	// Each banana's Z at collection, so the server can value its tier instead of
	// paying a flat count. Cleared when a segment is taken.
	private static readonly List<float> BananaPicks = new List<float>();

	public static void CountBanana()
	{
		CountBanana(0f);
	}

	public static void CountBanana(float posZ)
	{
		if (!Active) return;
		BananasCollected++;
		BananaPicks.Add(posZ);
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

	// Diagnostics are buffered in memory and only written to the log when the
	// server rejects a run, so an accepted run stays silent.
	private const int MaxDiagnostics = 64;
	private static readonly Queue<string> Diagnostics = new Queue<string>(MaxDiagnostics);

	public static void NoteDiagnostic(string message)
	{
		if (!Active || string.IsNullOrEmpty(message)) return;
		if (Diagnostics.Count >= MaxDiagnostics) Diagnostics.Dequeue();
		Diagnostics.Enqueue(message);
	}

	// Called only from the rejection path; clears the buffer either way.
	public static void FlushDiagnostics(string reason)
	{
		if (Diagnostics.Count == 0) return;
		StringBuilder builder = new StringBuilder();
		builder.Append("FGDEBUG run.rejected reason=").Append(reason).Append(" run=").Append(RunId);
		foreach (string entry in Diagnostics) builder.Append("\n  ").Append(entry);
		Diagnostics.Clear();
		UnityEngine.Debug.LogWarning(builder.ToString());
	}

	// Begin records a server-issued challenge. Without one the recorder stays idle
	// and the client falls back to unvalidated local play.
	public static void Begin(string runId, ulong seed, int tickRate, int segmentTicks)
	{
		RunId = runId;
		Seed = seed;
		TickRate = tickRate > 0 ? tickRate : DefaultTickRate;
		SegmentTicks = segmentTicks > 0 ? segmentTicks : DefaultSegmentTicks;
		Buffer.Clear();
		StateBuffer.Clear();
		_tick = 0;
		_nextSegment = 0;
		_lastSubmittedState = default;
		_rewardRandom = null;
		BananasCollected = 0;
		DiamondsCollected = 0;
		BananaPicks.Clear();
		Diagnostics.Clear();
		Active = true;
	}

	public static void Abandon()
	{
		Active = false;
		RunId = null;
		Buffer.Clear();
		StateBuffer.Clear();
		BananaPicks.Clear();
		_tick = 0;
		_nextSegment = 0;
		_rewardRandom = null;
	}

	// TakeBananaPicks reports pickups recorded since the last segment cut and
	// clears them. Serialized in the segment body, not in the state JSON.
	public static float[] TakeBananaPicks()
	{
		float[] picks = BananaPicks.ToArray();
		BananaPicks.Clear();
		return picks;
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
	public static bool Record(float inputX, float posX, float posZ, float speed, float score, bool invincible = false)
	{
		if (!Active)
		{
			return false;
		}
		Buffer.Add(Quantize(inputX));
		_tick++;
		StateBuffer.Add(new SegmentState
		{
			Tick = _tick,
			PosX = posX,
			PosZ = posZ,
			Speed = speed,
			Score = score,
			Bananas = BananasCollected,
			Diamonds = DiamondsCollected,
			Invincible = invincible,
		});
		return Buffer.Count >= SegmentTicks;
	}

	// TakeSegment hands off the buffered ticks and clears them. The caller owns
	// submission and retry; the tick counter keeps advancing across segments.
	public static bool TakeSegment(out int index, out string encoded, out SegmentState state)
	{
		index = _nextSegment;
		encoded = null;
		state = _lastSubmittedState;
		if (!Active || Buffer.Count == 0)
		{
			return false;
		}
		// A frame hitch can catch up several ticks past SegmentTicks; the server rejects
		// any non-final segment that is not exactly that long, so keep the remainder.
		int take = Buffer.Count < SegmentTicks ? Buffer.Count : SegmentTicks;
		encoded = Encode(Buffer, take);
		state = StateBuffer[take - 1];
		// The server replays exactly `take` ticks, so a reported tick beyond that is drift.
		NoteDiagnostic(string.Format("segment.cut index={0} take={1} stateTick={2} runTick={3} overhang={4}",
			index, take, state.Tick, _tick, _tick - state.Tick));
		_lastSubmittedState = state;
		Buffer.RemoveRange(0, take);
		StateBuffer.RemoveRange(0, take);
		_nextSegment++;
		return true;
	}

	// Encode chooses the shortest lossless representation. Legacy RLE remains
	// available for held input; adaptive frames use the server's ~ prefix.
	public static string Encode(List<sbyte> inputs)
	{
		return Encode(inputs, inputs.Count);
	}

	private static string Encode(List<sbyte> inputs, int count)
	{
		int legacySize = RlePayloadSize(inputs, count);
		SelectBinaryCodec(inputs, count, out byte codec, out int binarySize);
		if (1 + UnpaddedBase64Length(binarySize) < UnpaddedBase64Length(legacySize))
		{
			byte[] binary = EncodeBinary(inputs, count, codec, binarySize);
			return "~" + Unpad(System.Convert.ToBase64String(binary));
		}
		return Unpad(System.Convert.ToBase64String(EncodeRle(inputs, count, legacySize)));
	}

	private static byte[] EncodeRle(List<sbyte> inputs, int inputCount, int size)
	{
		byte[] encoded = new byte[size];
		EncodeRlePayload(encoded, 0, inputs, inputCount);
		return encoded;
	}

	private static void SelectBinaryCodec(List<sbyte> inputs, int inputCount, out byte codec, out int size)
	{
		const int headerSize = 4;
		int rawSize = headerSize + inputCount;
		int rleSize = headerSize + RlePayloadSize(inputs, inputCount);
		int deltaSize = headerSize + DeltaPayloadSize(inputs, inputCount);
		codec = 0;
		size = rawSize;
		if (rleSize < size)
		{
			codec = 1;
			size = rleSize;
		}
		if (deltaSize < size)
		{
			codec = 2;
			size = deltaSize;
		}
	}

	private static byte[] EncodeBinary(List<sbyte> inputs, int inputCount, byte codec, int size)
	{
		const int headerSize = 4;
		byte[] encoded = new byte[size];
		encoded[0] = 1;
		encoded[1] = codec;
		encoded[2] = (byte)(inputCount >> 8);
		encoded[3] = (byte)inputCount;
		if (codec == 0)
		{
			for (int index = 0; index < inputCount; index++)
			{
				encoded[headerSize + index] = unchecked((byte)inputs[index]);
			}
		}
		else if (codec == 1)
		{
			EncodeRlePayload(encoded, headerSize, inputs, inputCount);
		}
		else
		{
			EncodeDeltaPayload(encoded, headerSize, inputs, inputCount);
		}
		return encoded;
	}

	private static int UnpaddedBase64Length(int byteCount)
	{
		return (byteCount * 8 + 5) / 6;
	}

	private static int RlePayloadSize(List<sbyte> inputs, int inputCount)
	{
		int size = 0;
		for (int index = 0; index < inputCount;)
		{
			int count = 1;
			while (index + count < inputCount && inputs[index + count] == inputs[index] && count < 255)
			{
				count++;
			}
			size += 2;
			index += count;
		}
		return size;
	}

	private static void EncodeRlePayload(byte[] target, int offset, List<sbyte> inputs, int inputCount)
	{
		for (int index = 0; index < inputCount;)
		{
			int count = 1;
			while (index + count < inputCount && inputs[index + count] == inputs[index] && count < 255)
			{
				count++;
			}
			target[offset++] = (byte)count;
			target[offset++] = unchecked((byte)inputs[index]);
			index += count;
		}
	}

	private static int DeltaPayloadSize(List<sbyte> inputs, int inputCount)
	{
		int size = 1;
		for (int start = 1; start < inputCount; start += 8)
		{
			int count = System.Math.Min(8, inputCount - start);
			int width = DeltaBlockWidth(inputs, start, count);
			size += 1 + (count * width + 7) / 8;
		}
		return size;
	}

	private static void EncodeDeltaPayload(byte[] target, int offset, List<sbyte> inputs, int inputCount)
	{
		target[offset++] = unchecked((byte)inputs[0]);
		for (int start = 1; start < inputCount; start += 8)
		{
			int count = System.Math.Min(8, inputCount - start);
			int width = DeltaBlockWidth(inputs, start, count);
			target[offset++] = (byte)(((count - 1) << 4) | width);
			int bitOffset = 0;
			for (int index = 0; index < count; index++)
			{
				int delta = inputs[start + index] - inputs[start + index - 1];
				WritePackedBits(target, offset, bitOffset, width, ZigZag(delta));
				bitOffset += width;
			}
			offset += (bitOffset + 7) / 8;
		}
	}

	private static int DeltaBlockWidth(List<sbyte> inputs, int start, int count)
	{
		uint maximum = 0;
		for (int index = 0; index < count; index++)
		{
			int delta = inputs[start + index] - inputs[start + index - 1];
			uint encoded = ZigZag(delta);
			if (encoded > maximum) maximum = encoded;
		}
		int width = 0;
		while (maximum > 0)
		{
			width++;
			maximum >>= 1;
		}
		return width;
	}

	private static void WritePackedBits(byte[] target, int offset, int bitOffset, int width, uint value)
	{
		for (int bit = 0; bit < width; bit++)
		{
			if ((value & (1u << bit)) != 0)
			{
				target[offset + (bitOffset + bit) / 8] |= (byte)(1 << ((bitOffset + bit) % 8));
			}
		}
	}

	private static uint ZigZag(int value)
	{
		return unchecked((uint)((value << 1) ^ (value >> 31)));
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
	public static string StateJson(SegmentState state, bool alive, bool cleared)
	{
		var json = new StringBuilder(160);
		json.Append("{\"tick\":").Append(state.Tick);
		json.Append(",\"pos_x\":").Append(Round(state.PosX));
		json.Append(",\"pos_z\":").Append(Round(state.PosZ));
		json.Append(",\"speed\":").Append(Round(state.Speed));
		json.Append(",\"score\":").Append(Round(state.Score));
		json.Append(",\"bananas\":").Append(state.Bananas);
		json.Append(",\"diamonds\":").Append(state.Diamonds);
		json.Append(",\"invincible\":").Append(state.Invincible ? "true" : "false");
		json.Append(",\"alive\":").Append(alive ? "true" : "false");
		json.Append(",\"cleared\":").Append(cleared ? "true" : "false").Append('}');
		return json.ToString();
	}

	private static string Round(float value)
	{
		return value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
	}
}
