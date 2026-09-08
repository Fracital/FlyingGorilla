using System;
using System.Runtime.CompilerServices;

namespace EasyMobile
{
	public abstract class ConsentManager : IConsentRequirable
	{
		protected string mDataPrivacyConsentKey;

		[CompilerGenerated]
		private Action<ConsentStatus> m_DataPrivacyConsentUpdated;

		public virtual ConsentStatus DataPrivacyConsent
		{
			get
			{
				return ConsentStatus.Unknown;
			}
			private set
			{
			}
		}

		public event Action<ConsentStatus> DataPrivacyConsentUpdated
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		public virtual void GrantDataPrivacyConsent()
		{
		}

		public virtual void RevokeDataPrivacyConsent()
		{
		}
	}
}
