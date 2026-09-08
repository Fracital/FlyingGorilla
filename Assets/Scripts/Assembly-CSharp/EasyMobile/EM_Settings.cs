using UnityEngine;

namespace EasyMobile
{
	public class EM_Settings : ScriptableObject
	{
		private static EM_Settings sInstance;

		[SerializeField]
		private AdSettings mAdvertisingSettings;

		[SerializeField]
		private GameServicesSettings mGameServiceSettings;

		[SerializeField]
		private IAPSettings mInAppPurchaseSettings;

		[SerializeField]
		private NotificationsSettings mNotificationSettings;

		[SerializeField]
		private PrivacySettings mPrivacySettings;

		[SerializeField]
		private RatingRequestSettings mRatingRequestSettings;

		[SerializeField]
		private SharingSettings mSharingSettings;

		[SerializeField]
		private NativeApisSettings mNativeApisSettings;

		[SerializeField]
		private bool mRuntimeAutoInitialization;

		[SerializeField]
		private bool mIsAdModuleEnable;

		[SerializeField]
		private bool mIsIAPModuleEnable;

		[SerializeField]
		private bool mIsGameServiceModuleEnable;

		[SerializeField]
		private bool mIsNotificationModuleEnable;

		[SerializeField]
		private bool mIsSharingModuleEnable;

		public static EM_Settings Instance => null;

		public static AdSettings Advertising => null;

		public static GameServicesSettings GameServices => null;

		public static IAPSettings InAppPurchasing => null;

		public static PrivacySettings Privacy => null;

		public static NotificationsSettings Notifications => null;

		public static SharingSettings Sharing => null;

		public static NativeApisSettings NativeApis => null;

		public static RatingRequestSettings RatingRequest => null;

		public static bool IsRuntimeAutoInitializationEnabled => false;

		public static bool IsAdModuleEnable => false;

		public static bool IsIAPModuleEnable => false;

		public static bool IsGameServicesModuleEnable => false;

		public static bool IsNotificationsModuleEnable => false;

		public static EM_Settings LoadSettingsAsset()
		{
			return null;
		}

		public static bool IsCompositeModule(Module mod)
		{
			return false;
		}

		public static bool IsModuleEnable(Module mod)
		{
			return false;
		}

		public static bool IsSubmoduleEnable(Submodule submod)
		{
			return false;
		}
	}
}
