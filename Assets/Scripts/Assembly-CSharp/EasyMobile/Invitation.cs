namespace EasyMobile
{
	public class Invitation
	{
		private MatchType mInvitationType;

		private Participant mInviter;

		private uint mVariant;

		public MatchType InvitationType => MatchType.RealTime;

		public Participant Inviter => null;

		public uint Variant => 0u;

		public override string ToString()
		{
			return null;
		}

		protected Invitation(MatchType invType, Participant inviter, uint variant)
		{
		}
	}
}
