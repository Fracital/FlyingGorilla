using System.Collections.Generic;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;

public class PlayFabSendScore
{
	private static bool IsLoggedIn()
	{
		return PlayFabClientAPI.IsClientLoggedIn();
	}

	public static void PostEndlessModeScore(int score)
	{
		if (!IsLoggedIn())
		{
			return;
		}
		UpdatePlayerStatisticsRequest request = new UpdatePlayerStatisticsRequest();
		List<StatisticUpdate> list = new List<StatisticUpdate>();
		StatisticUpdate statisticUpdate = new StatisticUpdate();
		statisticUpdate.StatisticName = "EndlessModeScore";
		statisticUpdate.Value = score;
		list.Add(statisticUpdate);
		StatisticUpdate statisticUpdate2 = new StatisticUpdate();
		statisticUpdate2.StatisticName = string.Format("EndlessModeScore{0}", Inventory.PlayerRank);
		statisticUpdate2.Value = score;
		list.Add(statisticUpdate2);
		request.Statistics = list;
		PlayFabClientAPI.UpdatePlayerStatistics(request, delegate
		{
		}, delegate(PlayFabError error)
		{
			Debug.LogError(error);
		});
	}

	public static void PostSlotMachineLevel(int lv)
	{
		if (!IsLoggedIn())
		{
			return;
		}
		UpdatePlayerStatisticsRequest request = new UpdatePlayerStatisticsRequest();
		List<StatisticUpdate> list = new List<StatisticUpdate>();
		StatisticUpdate statisticUpdate = new StatisticUpdate();
		statisticUpdate.StatisticName = "SlotMachineLevel";
		statisticUpdate.Value = lv;
		list.Add(statisticUpdate);
		request.Statistics = list;
		PlayFabClientAPI.UpdatePlayerStatistics(request, delegate
		{
		}, delegate(PlayFabError error)
		{
			Debug.LogError(error);
		});
	}

	public static void PostLevelModeResult(int level)
	{
		if (!IsLoggedIn())
		{
			return;
		}
		UpdatePlayerStatisticsRequest request = new UpdatePlayerStatisticsRequest();
		List<StatisticUpdate> list = new List<StatisticUpdate>();
		StatisticUpdate statisticUpdate = new StatisticUpdate();
		statisticUpdate.StatisticName = "LevelMode";
		statisticUpdate.Value = level;
		list.Add(statisticUpdate);
		request.Statistics = list;
		PlayFabClientAPI.UpdatePlayerStatistics(request, delegate
		{
		}, delegate(PlayFabError error)
		{
			Debug.LogError(error);
		});
	}
}
