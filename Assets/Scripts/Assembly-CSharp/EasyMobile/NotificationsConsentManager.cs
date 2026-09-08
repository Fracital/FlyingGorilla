namespace EasyMobile
{
	public class NotificationsConsentManager : ConsentManager
	{
		private const string DATA_PRIVACY_CONSENT_KEY = "EM_Notifications_DataPrivacyConsent";

		private static NotificationsConsentManager sInstance;

		public static NotificationsConsentManager Instance => null;

		private NotificationsConsentManager(string key)
		{
		}
	}
}
