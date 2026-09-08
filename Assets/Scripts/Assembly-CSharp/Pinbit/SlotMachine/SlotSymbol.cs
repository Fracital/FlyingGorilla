using System;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	[Serializable]
	public class SlotSymbol
	{
		public GameObject prefab;

		public float weight = 1f;

		public LotteryPayoutType payoutType;

		public float win2PayoutValue;

		public float win3PayoutValue;

		public bool IsSmallWinAllowed => win2PayoutValue > 0f;

		public void Overwrite(SlotSymbol s)
		{
			// prefab is deliberately not copied; only the four value fields are overwritten.
			weight = s.weight;
			payoutType = s.payoutType;
			win2PayoutValue = s.win2PayoutValue;
			win3PayoutValue = s.win3PayoutValue;
		}
	}
}
