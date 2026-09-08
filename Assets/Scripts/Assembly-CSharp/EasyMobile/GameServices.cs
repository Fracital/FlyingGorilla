using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SocialPlatforms;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	public class GameServices : MonoBehaviour
	{
		private struct LoadScoreRequest
		{
			public bool useLeaderboardDefault;

			public bool loadLocalUserScore;

			public string leaderboardName;

			public string leaderboardId;

			public int fromRank;

			public int scoreCount;

			public TimeScope timeScope;

			public UserScope userScope;

			public Action<string, IScore[]> callback;
		}

		public delegate void InvitationReceivedDelegate(Invitation invitation, bool shouldAutoAccept);

		[CompilerGenerated]
		private sealed class _003CCRAutoInit_003Ed__19 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public float delay;

			object IEnumerator<object>.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			object IEnumerator.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			[DebuggerHidden]
			public _003CCRAutoInit_003Ed__19(int _003C_003E1__state)
			{
			}

			[DebuggerHidden]
			void IDisposable.Dispose()
			{
			}

			private bool MoveNext()
			{
				return false;
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}
		}

		[CompilerGenerated]
		private static Action m_UserLoginSucceeded;

		[CompilerGenerated]
		private static Action m_UserLoginFailed;

		private static bool isLoadingScore;

		private static List<LoadScoreRequest> loadScoreRequests;

		private const string ANDROID_LOGIN_REQUEST_NUMBER_PPKEY = "SGLIB_ANDROID_LOGIN_REQUEST_NUMBER";

		private const string USER_CALLED_LOG_OUT_IN_PREVIOUS_SESSION = "SGLIB_USER_CALLED_LOG_OUT_IN_PREVIOUS_SESSION";

		private static ITurnBasedMultiplayerClient sTurnBasedClient;

		private static IRealTimeMultiplayerClient sRealTimeClient;

		private static InvitationReceivedDelegate sInvitationDelegate;

		private static ISavedGameClient sSavedGameClient;

		public static GameServices Instance { get; private set; }

		public static ILocalUser LocalUser => null;

		public static ITurnBasedMultiplayerClient TurnBased => null;

		public static IRealTimeMultiplayerClient RealTime => null;

		public static InvitationReceivedDelegate InvitationDelegate => null;

		public static ISavedGameClient SavedGames => null;

		public static event Action UserLoginSucceeded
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

		public static event Action UserLoginFailed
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

		private void Awake()
		{
		}

		private void Start()
		{
		}

		[IteratorStateMachine(typeof(_003CCRAutoInit_003Ed__19))]
		private IEnumerator CRAutoInit(float delay)
		{
			return null;
		}

		public static void ManagedInit()
		{
		}

		public static void Init()
		{
		}

		public static bool IsInitialized()
		{
			return false;
		}

		public static void ShowLeaderboardUI()
		{
		}

		public static void ShowLeaderboardUI(string leaderboardName)
		{
		}

		public static void ShowLeaderboardUI(string leaderboardName, TimeScope timeScope)
		{
		}

		public static void ShowAchievementsUI()
		{
		}

		public static void ReportScore(long score, string leaderboardName, Action<bool> callback = null)
		{
		}

		public static void RevealAchievement(string achievementName, Action<bool> callback = null)
		{
		}

		public static void UnlockAchievement(string achievementName, Action<bool> callback = null)
		{
		}

		public static void ReportAchievementProgress(string achievementName, double progress, Action<bool> callback = null)
		{
		}

		public static void LoadFriends(Action<IUserProfile[]> callback)
		{
		}

		public static void LoadUsers(string[] userIds, Action<IUserProfile[]> callback)
		{
		}

		public static void LoadScores(string leaderboardName, Action<string, IScore[]> callback)
		{
		}

		public static void LoadScores(string leaderboardName, int fromRank, int scoreCount, TimeScope timeScope, UserScope userScope, Action<string, IScore[]> callback)
		{
		}

		public static void LoadLocalUserScore(string leaderboardName, Action<string, IScore> callback)
		{
		}

		public static Leaderboard GetLeaderboardByName(string leaderboardName)
		{
			return null;
		}

		public static Achievement GetAchievementByName(string achievementName)
		{
			return null;
		}

		public static string GetServerAuthCode()
		{
			return null;
		}

		public static void GetAnotherServerAuthCode(bool reAuthenticateIfNeeded, Action<string> callback)
		{
		}

		public static void SignOut()
		{
		}

		private static void DoReportScore(long score, string leaderboardId, Action<bool> callback)
		{
		}

		private static void DoReportAchievementProgress(string achievementId, double progress, Action<bool> callback)
		{
		}

		private static void DoNextLoadScoreRequest()
		{
		}

		private static void ProcessAuthentication(bool success)
		{
		}

		private static void ProcessLoadedAchievements(IAchievement[] achievements)
		{
		}

		public static void RegisterInvitationDelegate(InvitationReceivedDelegate invitationDelegate)
		{
		}

		private static ITurnBasedMultiplayerClient GetTurnBasedMultiplayerClient()
		{
			return null;
		}

		private static IRealTimeMultiplayerClient GetRealTimeMultiplayerClient()
		{
			return null;
		}

		private static ISavedGameClient GetSavedGameClient()
		{
			return null;
		}
	}
}
