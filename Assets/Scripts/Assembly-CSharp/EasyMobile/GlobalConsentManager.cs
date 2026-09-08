namespace EasyMobile
{
	public class GlobalConsentManager : ConsentManager
	{
		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Global_DataPrivacyConsent";

		private static GlobalConsentManager sInstance;

		public static GlobalConsentManager Instance => null;

		private GlobalConsentManager(string key)
		{
		}
	}
}
