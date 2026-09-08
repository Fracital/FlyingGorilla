using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class PrivacySettings
	{
		[SerializeField]
		private ConsentDialog mDefaultConsentDialog;

		[SerializeField]
		private ConsentDialogComposerSettings mConsentDialogComposerSettings;

		[SerializeField]
		private bool mIsAppTrackingEnabled;

		[SerializeField]
		private AppTrackingSettings mAppTrackingSettings;

		public ConsentDialog DefaultConsentDialog => null;

		public bool IsAppTrackingEnabled => false;

		public AppTrackingSettings AppTracking => null;
	}
}
