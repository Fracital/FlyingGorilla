using System;
using System.Collections.Generic;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;

public class PlayFabLeaderboard : MonoBehaviour
{
	private const string RankedPrefix = "ranked:";

	private static PlayerLeaderboardEntry Map(RankedApi.Entry entry, string board)
	{
		return new PlayerLeaderboardEntry { PlayFabId = RankedPrefix + board + ":" + entry.player_id, DisplayName = entry.display_name, StatValue = entry.score, Position = entry.position };
	}

	public static string BoardQuery(string board)
	{
		if (board == "LevelMode") return "&mode=level";
		if (board == "EndlessModeScore") return "&mode=endless";
		const string endlessClassPrefix = "EndlessModeScore";
		if (board != null && board.StartsWith(endlessClassPrefix, StringComparison.Ordinal)
			&& int.TryParse(board.Substring(endlessClassPrefix.Length), out int playerClass))
			return "&mode=endless&class=" + playerClass;
		if (board == "LotteryMachineLevel" || board == "SlotMachineLevel") return "&mode=slot";
		return null;
	}

	// OFFLINE SHIM: helper with no v3.10 counterpart; lets offline callers render an empty board.
	private static GetLeaderboardResult EmptyLeaderboard()
	{
		GetLeaderboardResult result = new GetLeaderboardResult();
		result.Leaderboard = new List<PlayerLeaderboardEntry>();
		return result;
	}

	public static void FetchLeaderboard(Action<GetLeaderboardResult> callback, string leaderboardName, int startPosition = 0, int maxResultCount = 100)
	{
		string query = BoardQuery(leaderboardName);
		if (query == null)
		{
			PopupUI.ShowToast("Unknown leaderboard: " + leaderboardName);
			callback(EmptyLeaderboard());
			return;
		}
		RankedApi.Instance.Board(query, maxResultCount, startPosition, delegate(RankedApi.Entry[] entries, string failure)
		{
			GetLeaderboardResult result = EmptyLeaderboard();
			foreach (RankedApi.Entry entry in entries) if (entry != null) result.Leaderboard.Add(Map(entry, leaderboardName));
			if (failure != null) PopupUI.ShowToast("Ranked leaderboard unavailable: " + failure);
			callback(result);
		});
	}

	public static void FetchPlayerRanking(Action<PlayerLeaderboardEntry> callback, string leaderboardName)
	{
		string query = BoardQuery(leaderboardName);
		if (query == null)
		{
			callback(null);
			return;
		}
		RankedApi.Instance.MyBoard(query, delegate(RankedApi.Entry entry, string failure)
		{
			if (failure != null) PopupUI.ShowToast("Your ranked position is unavailable: " + failure);
			callback(entry == null ? null : Map(entry, leaderboardName));
		});
	}

	public static string SelectedModeBoard()
	{
		return GamePlayManager.IsEndlessSelected ? "EndlessModeScore" : "LevelMode";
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
