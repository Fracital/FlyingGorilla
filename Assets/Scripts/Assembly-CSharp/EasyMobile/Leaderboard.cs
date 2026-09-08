using System;

namespace EasyMobile
{
	[Serializable]
	public class Leaderboard : GameServicesItem
	{
		public Leaderboard(string name, string iosId, string androidId)
			: base(null, null, null)
		{
		}
	}
}
