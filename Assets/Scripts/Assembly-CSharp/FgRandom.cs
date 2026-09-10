// Deterministic PRNG shared with the server. Any change must be mirrored in
// server/internal/fgrand/rand.go and re-verified against fgrand-parity.json.
public sealed class FgRandom
{
	private ulong _state;

	public FgRandom(ulong seed)
	{
		_state = seed;
	}

	// Mirrors fgrand.Seed: the run seed is derived from a shared secret so a
	// client cannot pick its own level layout.
	public static ulong Seed(byte[] secret, string label, string runId)
	{
		byte[] mac;
		using (var hmac = new System.Security.Cryptography.HMACSHA256(secret))
		{
			mac = hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes("fg-api/" + label + "/v1:" + runId));
		}
		ulong seed = 0UL;
		for (int index = 0; index < 8; index++)
		{
			seed = (seed << 8) | mac[index];
		}
		return seed;
	}

	public ulong NextUlong()
	{
		_state += 0x9E3779B97F4A7C15UL;
		ulong value = _state;
		value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
		value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
		return value ^ (value >> 31);
	}

	public uint NextUint()
	{
		return (uint)(NextUlong() >> 32);
	}

	// Returns a value in [min, max). Rejection sampling keeps it unbiased and
	// bit-identical to the Go implementation.
	public int Range(int min, int max)
	{
		if (max <= min)
		{
			return min;
		}
		uint bound = (uint)(max - min);
		uint threshold = (uint)(0x100000000UL % bound);
		while (true)
		{
			uint draw = NextUint();
			if (draw >= threshold)
			{
				return min + (int)(draw % bound);
			}
		}
	}

	// Returns a value in [0, 1) using 24 bits, which float represents exactly.
	public float NextFloat()
	{
		return (float)(NextUlong() >> 40) / 16777216f;
	}
}
