using System.Collections.Generic;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class ReelsController : MonoBehaviour
	{
		public List<Reel> reels;

		public List<int> order;

		public void Initialize(GameObject[] symbols)
		{
			for (int i = 0; i < reels.Count; i++)
			{
				reels[i].Initialize(symbols);
			}
		}

		public void StopSpin(int i)
		{
			reels[order[i]].StopSpin();
		}

		public void StartSpin(int[] result)
		{
			if (reels.Count != 0)
			{
				// v3.10 bug: loop is bounded by result.Length, not reels.Count, so a longer result overruns reels.
				for (int i = 0; i < result.Length; i++)
				{
					reels[i].StartSpin(result[i]);
				}
			}
		}
	}
}
