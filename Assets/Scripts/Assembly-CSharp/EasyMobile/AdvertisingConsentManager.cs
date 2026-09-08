namespace EasyMobile
{
	public class AdvertisingConsentManager : ConsentManager
	{
		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Ads_DataPrivacyConsent";

		private static AdvertisingConsentManager sInstance;

		public static AdvertisingConsentManager Instance => null;

		private AdvertisingConsentManager(string key)
		{
		}
	}
}
