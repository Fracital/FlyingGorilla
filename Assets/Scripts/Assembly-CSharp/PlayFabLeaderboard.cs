using System;
using System.Collections.Generic;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;

public class PlayFabLeaderboard : MonoBehaviour
{
	// OFFLINE SHIM: helper with no v3.10 counterpart; lets offline callers render an empty board.
	private static GetLeaderboardResult EmptyLeaderboard()
	{
		GetLeaderboardResult result = new GetLeaderboardResult();
		result.Leaderboard = new List<PlayerLeaderboardEntry>();
		return result;
	}

	public static void FetchLeaderboard(Action<GetLeaderboardResult> callback, string leaderboardName, int startPosition = 0, int maxResultCount = 100)
	{
		// OFFLINE SHIM: v3.10 fired this unconditionally and left the error delegate empty,
		// OFFLINE SHIM: so an unreachable backend never invoked the callback and the
		// OFFLINE SHIM: leaderboard UI waited forever. Offline we call back with an empty board.
		if (!PlayFabClientAPI.IsClientLoggedIn())
		{
			OfflineBackend.Warn("PlayFab:GetLeaderboard", "returning empty leaderboard");
			callback(EmptyLeaderboard());
			return;
		}
		GetLeaderboardRequest request = new GetLeaderboardRequest();
		request.StatisticName = leaderboardName;
		request.StartPosition = startPosition;
		request.MaxResultsCount = maxResultCount;
		PlayFabClientAPI.GetLeaderboard(request, delegate(GetLeaderboardResult result)
		{
			callback(result);
		}, delegate(PlayFabError error)
		{
			// OFFLINE SHIM: v3.10 swallowed this; surface it and unblock the UI.
			OfflineBackend.MarkPlayFabOffline(error.GenerateErrorReport());
			callback(EmptyLeaderboard());
		});
	}

	public static void FetchPlayerRanking(Action<PlayerLeaderboardEntry> callback, string leaderboardName)
	{
		// OFFLINE SHIM: v3.10 indexed Leaderboard[0] with no count check (IndexOutOfRange on an
		// OFFLINE SHIM: empty board) and left the error delegate empty. Offline we skip the
		// OFFLINE SHIM: callback so the caller keeps its authored placeholder text.
		if (!PlayFabClientAPI.IsClientLoggedIn())
		{
			OfflineBackend.Warn("PlayFab:GetLeaderboardAroundPlayer", "no player ranking available");
			return;
		}
		GetLeaderboardAroundPlayerRequest request = new GetLeaderboardAroundPlayerRequest();
		request.StatisticName = leaderboardName;
		request.MaxResultsCount = 1;
		PlayFabClientAPI.GetLeaderboardAroundPlayer(request, delegate(GetLeaderboardAroundPlayerResult result)
		{
			if (result.Leaderboard != null && result.Leaderboard.Count > 0)
			{
				callback(result.Leaderboard[0]);
			}
			else
			{
				// OFFLINE SHIM: empty board would have thrown IndexOutOfRangeException in v3.10.
				OfflineBackend.Warn("PlayFab:PlayerRanking", "player has no ranked entry");
			}
		}, delegate(PlayFabError error)
		{
			OfflineBackend.MarkPlayFabOffline(error.GenerateErrorReport());
		});
	}

	public static void GetEndlessModeLeaderBoard(Action<GetLeaderboardResult> callback)
	{
		FetchLeaderboard(callback, "EndlessModeScore");
	}

	public static void GetClassSeparatedLeaderBoard(int rank, Action<GetLeaderboardResult> callback)
	{
		FetchLeaderboard(callback, string.Format("EndlessModeScore{0}", rank));
	}

	public static void GetEndlessPlayerRanking(Action<PlayerLeaderboardEntry> callback)
	{
		FetchPlayerRanking(callback, "EndlessModeScore");
	}

	public static void GetClassSeparatedPlayerRanking(Action<PlayerLeaderboardEntry> callback)
	{
		FetchPlayerRanking(callback, string.Format("EndlessModeScore{0}", Inventory.PlayerRank));
	}
}
