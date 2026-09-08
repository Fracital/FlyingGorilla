using System;
using System.Collections.Generic;

namespace EasyMobile
{
	[Serializable]
	public class MatchOutcome
	{
		public enum ParticipantResult
		{
			CustomPlacement = -1,
			None = 0,
			Won = 1,
			Lost = 2,
			Tied = 3
		}

		public const uint PlacementUnset = 0u;

		private List<string> mParticipantIds;

		private Dictionary<string, uint> mPlacements;

		private Dictionary<string, ParticipantResult> mResults;

		public List<string> ParticipantIds => null;

		public void SetParticipantResult(string participantId, ParticipantResult result)
		{
		}

		public void SetParticipantPlacement(string participantId, uint placement)
		{
		}

		private void SetParticipantResultAndPlacement(string participantId, ParticipantResult result, uint placement)
		{
		}

		public ParticipantResult GetParticipantResult(string participantId)
		{
			return ParticipantResult.None;
		}

		public uint GetParticipantPlacement(string participantId)
		{
			return 0u;
		}

		public override string ToString()
		{
			return null;
		}
	}
}
