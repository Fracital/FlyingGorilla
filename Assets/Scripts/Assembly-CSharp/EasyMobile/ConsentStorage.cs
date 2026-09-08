namespace EasyMobile
{
	public static class ConsentStorage
	{
		public const int UnknownConsentStoredValue = -1;

		public const int RevokedConsentStoredValue = 0;

		public const int GrantedConsentStoredValue = 1;

		public static ConsentStatus ReadConsent(string key)
		{
			return ConsentStatus.Unknown;
		}

		public static void SaveConsent(string key, ConsentStatus consent)
		{
		}
	}
}
