using System;
using UnityEngine;

namespace EasyMobile
{
	[Serializable]
	public class GameServicesSettings
	{
		public enum GpgsGravity
		{
			Top = 0,
			Bottom = 1,
			Left = 2,
			Right = 3,
			CenterHorizontal = 4
		}

		[SerializeField]
		private bool mAutoInit;

		[SerializeField]
		private bool mAutoInitAfterUserLogout;

		[SerializeField]
		[Range(0f, 120f)]
		private float mAutoInitDelay;

		[Range(0f, 30f)]
		[SerializeField]
		private int mAndroidMaxLoginRequests;

		[SerializeField]
		private bool mGpgsDebugLogEnabled;

		[SerializeField]
		private GpgsGravity mGpgsPopupGravity;

		[SerializeField]
		private bool mGpgsShouldRequestServerAuthCode;

		[SerializeField]
		private bool mGpgsForceRefreshServerAuthCode;

		[SerializeField]
		private string[] mGpgsOauthScopes;

		[SerializeField]
		private Leaderboard[] mLeaderboards;

		[SerializeField]
		private Achievement[] mAchievements;

		[SerializeField]
		private string mAndroidXmlResources;

		[SerializeField]
		private bool mEnableMultiplayer;

		[SerializeField]
		private bool mEnableSavedGames;

		[SerializeField]
		private SavedGameConflictResolutionStrategy mAutoConflictResolutionStrategy;

		[SerializeField]
		private GPGSSavedGameDataSource mGpgsDataSource;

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

		public bool IsAutoInitAfterUserLogout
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

		public int AndroidMaxLoginRequests => 0;

		public bool GgpsDebugLogEnabled
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public GpgsGravity GpgsPopupGravity
		{
			get
			{
				return GpgsGravity.Top;
			}
			set
			{
			}
		}

		public bool GpgsShouldRequestServerAuthCode
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public bool GpgsForceRefreshServerAuthCode
		{
			get
			{
				return false;
			}
			set
			{
			}
		}

		public string[] GpgsOauthScopes
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Leaderboard[] Leaderboards
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public Achievement[] Achievements
		{
			get
			{
				return null;
			}
			set
			{
			}
		}

		public bool IsMultiplayerEnabled => false;

		public bool IsSavedGamesEnabled => false;

		public SavedGameConflictResolutionStrategy AutoConflictResolutionStrategy
		{
			get
			{
				return SavedGameConflictResolutionStrategy.UseBase;
			}
			set
			{
			}
		}

		public GPGSSavedGameDataSource GPGSDataSource
		{
			get
			{
				return GPGSSavedGameDataSource.ReadCacheOrNetwork;
			}
			set
			{
			}
		}
	}
}
