using System;
using System.Collections.Generic;
using System.Linq;

namespace Pinbit.SlotMachine
{
	[Serializable]
	public class SlotRandom
	{
		public List<int> result;

		private int symbolCount;

		private float[] weights;

		private float weightSum;

		public SlotRandom(float[] weight)
		{
			weights = weight;
			symbolCount = weight.Length;
			weightSum = weights.Sum();
		}

		public void Generate(float bigWinRate, float smallWinRate)
		{
			float bigRoll = UnityEngine.Random.Range(0f, 1f);
			float smallRoll = UnityEngine.Random.Range(0f, 1f);
			if (bigRoll > bigWinRate)
			{
				if (smallRoll > smallWinRate)
				{
					// v3.10 bug: the three losing reels are drawn independently over shrinking
					// exclusive ranges, so nothing stops them matching and paying out as a win.
					int first = UnityEngine.Random.Range(0, symbolCount);
					int second = UnityEngine.Random.Range(0, symbolCount - 1);
					int third = UnityEngine.Random.Range(0, symbolCount - 2);
					result = new List<int> { first, second, third };
				}
				else
				{
					int win = WeightedRandom();
					int offset = UnityEngine.Random.Range(0, symbolCount - 1);
					int other = ((win > offset) ? offset : (offset + 1));
					// v3.10 bug: [win, other, win] is a reach, not an IsWin2 hit, so half the
					// rolls that pass smallWinRate produce no payout at all.
					result = ((UnityEngine.Random.Range(0f, 1f) < 0.5f)
						? new List<int> { win, other, win }
						: new List<int> { other, win, win });
				}
			}
			else
			{
				int win2 = WeightedRandom();
				result = new List<int> { win2, win2, win2 };
			}
		}

		public void Generate()
		{
			result = new List<int> { WeightedRandom(), WeightedRandom(), WeightedRandom() };
		}

		public bool IsReach()
		{
			return result[0] == result[2];
		}

		private int WeightedRandom()
		{
			float roll = UnityEngine.Random.Range(0f, weightSum);
			for (int i = 0; i < weights.Length; i++)
			{
				roll -= weights[i];
				if (roll < 0f)
				{
					return i;
				}
			}
			// Fallback indexes weights, not symbolCount; equal only because .ctor derives one from the other.
			return weights.Length - 1;
		}

		private bool RandomRate(float x)
		{
			return UnityEngine.Random.Range(0f, 1f) <= x;
		}

		public bool IsWinNotice()
		{
			// Gate does not go through RandomRate, so the 0.6f threshold is inverted relative to it.
			if (UnityEngine.Random.Range(0f, 1f) > 0.6f)
			{
				if (IsWin3())
				{
					return true;
				}
				float p = 1f / (float)symbolCount * (1f / (float)symbolCount);
				if (UnityEngine.Random.Range(0f, 1f) <= p * 1.2f)
				{
					return true;
				}
				if (IsReach() && UnityEngine.Random.Range(0f, 1f) <= p * (float)symbolCount)
				{
					return true;
				}
			}
			return false;
		}

		public bool IsWin2()
		{
			if (result[0] != result[1] && result[1] != result[2])
			{
				return false;
			}
			return result[0] != result[2];
		}

		public bool IsWin3()
		{
			return result[0] == result[1] && result[1] == result[2];
		}

		public bool IsWin()
		{
			return IsWin2() || IsWin3();
		}
	}
}
