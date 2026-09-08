using System;

namespace EasyMobile
{
	[Serializable]
	public class Achievement : GameServicesItem
	{
		public Achievement(string name, string iosId, string androidId)
			: base(null, null, null)
		{
		}
	}
}
