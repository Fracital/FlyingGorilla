namespace EasyMobile
{
	public class TurnBasedMatch
	{
		public enum MatchStatus
		{
			Unknown = 0,
			Active = 1,
			Ended = 2,
			Matching = 3,
			Cancelled = 4,
			Expired = 5,
			Deleted = 6
		}

		private string mMatchId;

		private int mPlayerCount;

		private byte[] mData;

		private string mSelfParticipantId;

		private Participant[] mParticipants;

		private string mCurrentParticipantId;

		private MatchStatus mMatchStatus;

		public string MatchId => null;

		public int PlayerCount => 0;

		public bool HasVacantSlot => false;

		public bool IsMyTurn => false;

		public byte[] Data => null;

		public string SelfParticipantId => null;

		public Participant Self => null;

		public Participant[] Participants => null;

		public string CurrentParticipantId => null;

		public Participant CurrentParticipant => null;

		public MatchStatus Status => MatchStatus.Unknown;

		public Participant GetParticipant(string participantId)
		{
			return null;
		}

		public override string ToString()
		{
			return null;
		}

		protected TurnBasedMatch(string matchId, int playerCount, byte[] data, string selfParticipantId, Participant[] participants, string currentParticipantId, MatchStatus matchStatus)
		{
		}
	}
}
