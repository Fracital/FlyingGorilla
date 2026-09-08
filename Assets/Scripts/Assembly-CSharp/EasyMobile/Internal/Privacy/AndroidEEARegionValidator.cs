using UnityEngine;

namespace EasyMobile.Internal.Privacy
{
	internal class AndroidEEARegionValidator : BaseNativeEEARegionValidator
	{
		protected const string AndroidClassName = "com.sglib.easymobile.androidnative.gdpr.EEARegionChecker";

		protected const string NativeLocaleValidationMethod = "GetCountryCodeViaLocale";

		protected const string NativeTelephonyValidationMethod = "GetCountryCodeViaTelephony";

		protected const string NativeTimezoneValidationMethod = "ValidateEEARegionViaTimezone";

		protected AndroidJavaClass nativeValidator;

		protected override string GoogleServiceUrl => null;

		public override string GetCountryCodeViaLocale()
		{
			return null;
		}

		public override string GetCountryCodeViaTelephony()
		{
			return null;
		}

		public override EEARegionStatus ValidateViaTimezone()
		{
			return EEARegionStatus.Unknown;
		}
	}
}
