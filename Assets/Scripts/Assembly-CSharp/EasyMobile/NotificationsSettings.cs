using System;
using System.Collections.Generic;
using EasyMobile.Internal;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class NotificationsSettings : IAndroidPermissionRequired
	{
		public const string DEFAULT_CATEGORY_ID = "notification.category.default";

		public const string DEFAULT_CATEGORY_NAME = "Default";

		[SerializeField]
		private bool mAutoInit;

		[SerializeField]
		[Range(0f, 60f)]
		private float mAutoInitDelay;

		[SerializeField]
		[EnumFlags]
		private NotificationAuthOptions mIosAuthOptions;

		[SerializeField]
		private PushNotificationProvider mPushNotificationService;

		[SerializeField]
		private string mOneSignalAppId;

		[SerializeField]
		private string[] mFirebaseTopics;

		[SerializeField]
		private NotificationCategoryGroup[] mCategoryGroups;

		[SerializeField]
		private NotificationCategory mDefaultCategory;

		[SerializeField]
		private NotificationCategory[] mUserCategories;

		[SerializeField]
		private List<AndroidPermission> mAndroidPermissions;

		public bool IsAutoInit
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public float AutoInitDelay
		{
			get
			{
				return 0f;
			}
			set
			{
			}
		}

		public NotificationAuthOptions iOSAuthOptions
		{
			get
			{
				return (NotificationAuthOptions)0;
			}
			set
			{
			}
		}

		public PushNotificationProvider PushNotificationService
		{
			get
			{
				return PushNotificationProvider.None;
			}
			set
			{
			}
		}

		public string OneSignalAppId
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public string[] FirebaseTopics
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public NotificationCategoryGroup[] CategoryGroups
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public NotificationCategory DefaultCategory
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public NotificationCategory[] UserCategories
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public NotificationCategory GetCategoryWithId(string categoryId)
		{
			return null;
		}

		public List<AndroidPermission> GetAndroidPermissions()
		{
			return null;
		}
	}
}
