using System;
using System.Collections.Generic;
using System.Linq;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;

public class LeaderboardUiManager : MonoBehaviour
{
	public TextMeshProUGUI leaderboardTitle;

	public LeaderboardScrollView scrollView;

	public LeaderboardCell userCell;

	private TimeSpan resetTime = TimeSpan.Zero;

	public List<LeaderboardStyle> leaderboardList;

	private LeaderboardStyle leaderboardStyle;

	private UIView uiView;

	private string currentLeaderboardName;

	private void Start()
	{
	}

	public void ShowClassSeparatedLeaderboard()
	{
		ShowLeaderboard(string.Format("EndlessModeScore{0}", Inventory.PlayerRank));
	}

	public void ShowLeaderboard(string leaderboardName)
	{
		if (!uiView)
		{
			uiView = GetComponent<UIView>();
		}
		uiView.Show();
		if (!(leaderboardName == currentLeaderboardName))
		{
			currentLeaderboardName = leaderboardName;
			UpdateUiStyle(currentLeaderboardName);
			UpdateLeaderBoard(currentLeaderboardName);
		}
	}

	private void UpdateUiStyle(string leaderboardName)
	{
		leaderboardStyle = leaderboardList.FirstOrDefault((LeaderboardStyle x) => x.leaderboardName == leaderboardName);
		if (leaderboardStyle == null || leaderboardStyle.title.IsEmpty)
		{
			leaderboardTitle.text = leaderboardName;
		}
		else
		{
			leaderboardTitle.text = LocalizationSafe.Get(leaderboardStyle.title) + leaderboardStyle.titleExtension;
		}
	}

	private void UpdateLeaderBoard(string leaderboardName)
	{
		PlayFabLeaderboard.FetchLeaderboard(GetLeaderboardResult, leaderboardName);
		PlayFabLeaderboard.FetchPlayerRanking(GetPlayerRankingResult, leaderboardName);
	}

	private void GetLeaderboardResult(GetLeaderboardResult res)
	{
		while (res.Leaderboard.Count <= 19)
		{
			PlayerLeaderboardEntry playerLeaderboardEntry = new PlayerLeaderboardEntry();
			playerLeaderboardEntry.Position = res.Leaderboard.Count + 1;
			res.Leaderboard.Add(playerLeaderboardEntry);
		}
		scrollView.UpdateData(res.Leaderboard);
		scrollView.SelectCell(0);
		resetTime = (res.NextReset - DateTime.UtcNow) ?? TimeSpan.Zero;
		UpdateResetTimeText();
	}

	private void GetPlayerRankingResult(PlayerLeaderboardEntry res)
	{
		userCell.UpdateContent(res);
	}

	private void UpdateResetTimeText()
	{
		resetTime = resetTime.Subtract(TimeSpan.FromMinutes(1.0));
		if (resetTime.TotalSeconds < 0.0)
		{
			leaderboardTitle.text = LocalizationSafe.Get(leaderboardStyle.title) + leaderboardStyle.titleExtension;
		}
		else
		{
			// v3.10 bug: appends onto the current label, so repeated refreshes stack the countdown suffix.
			leaderboardTitle.text = leaderboardTitle.text + string.Format("\n{0:F0}h{1:00}m", resetTime.TotalHours, resetTime.Minutes);
		}
	}
}
