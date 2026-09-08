using System;

namespace EasyMobile
{
	public static class Privacy
	{
		private static IAppTrackingManager sAppTrackingManager;

		public static IAppTrackingManager AppTrackingManager => null;

		public static ConsentStatus GlobalDataPrivacyConsent => ConsentStatus.Unknown;

		public static void IsInEEARegion(Action<EEARegionStatus> callback)
		{
		}

		public static ConsentDialog GetDefaultConsentDialog()
		{
			return null;
		}

		public static ConsentDialog ShowDefaultConsentDialog(bool dismissible = false)
		{
			return null;
		}

		public static void GrantGlobalDataPrivacyConsent()
		{
		}

		public static void RevokeGlobalDataPrivacyConsent()
		{
		}
	}
}
