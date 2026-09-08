namespace EasyMobile
{
	public class MatchRequest
	{
		public const uint MinVariant = 0u;

		public const uint MaxVariant = 511u;

		private uint mMinPlayers;

		private uint mMaxPlayers;

		private uint mVariant;

		private uint mExclusiveBitmask;

		public uint MinPlayers
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public uint MaxPlayers
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public uint Variant
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public uint ExclusiveBitmask
		{
			get
			{
				return 0u;
			}
			set
			{
			}
		}

		public static uint GetMaxPlayersAllowed(MatchType matchType)
		{
			return 0u;
		}
	}
}
