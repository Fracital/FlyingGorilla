using System;

namespace EasyMobile
{
	public interface IConsentRequirable
	{
		ConsentStatus DataPrivacyConsent { get; }

		event Action<ConsentStatus> DataPrivacyConsentUpdated;

		void GrantDataPrivacyConsent();

		void RevokeDataPrivacyConsent();
	}
}
