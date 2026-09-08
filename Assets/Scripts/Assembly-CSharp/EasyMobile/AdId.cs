using System;

namespace EasyMobile
{
	[Serializable]
	public class AdId : CrossPlatformId
	{
		public override string IosId => null;

		public override string AndroidId => null;

		public AdId(string iOSId, string androidId)
			: base(null, null)
		{
		}
	}
}
