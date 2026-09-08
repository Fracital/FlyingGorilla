namespace EasyMobile
{
	public static class EEACountriesExtension
	{
		public static bool IsEEACountry(this string countryCode)
		{
			return false;
		}

		public static EEACountries ToEEACountry(this string countryCode)
		{
			return EEACountries.None;
		}
	}
}
