using GoogleMobileAds.Common.Mediation.IronSource;

namespace GoogleMobileAds.Android.Mediation.IronSource
{
	public class IronSourceClient : IIronSourceClient
	{
		private static IronSourceClient instance;

		public static IronSourceClient Instance => null;

		private IronSourceClient()
		{
		}

		public void SetConsent(bool consent)
		{
		}
	}
}
