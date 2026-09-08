using System;

namespace EasyMobile
{
	public class Participant : IComparable<Participant>
	{
		public enum ParticipantStatus
		{
			Unknown = 0,
			NotInvitedYet = 1,
			Matching = 2,
			Invited = 3,
			Declined = 4,
			Joined = 5,
			Unresponsive = 6,
			Left = 7,
			Done = 8
		}

		private string mDisplayName;

		private string mParticipantId;

		private ParticipantStatus mStatus;

		private Player mPlayer;

		private bool mIsConnectedToRoom;

		public string DisplayName => null;

		public string ParticipantId => null;

		public ParticipantStatus Status => ParticipantStatus.Unknown;

		public Player Player => null;

		public bool IsConnectedToRoom => false;

		public override string ToString()
		{
			return null;
		}

		public int CompareTo(Participant other)
		{
			return 0;
		}

		public bool Equals(Participant obj)
		{
			return false;
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		private bool IsEqual(Participant other)
		{
			return false;
		}

		protected Participant(string displayName, string participantId, ParticipantStatus status, Player player, bool connectedToRoom)
		{
		}
	}
}
