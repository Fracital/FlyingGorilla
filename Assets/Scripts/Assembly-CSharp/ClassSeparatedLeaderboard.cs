using System;
using PlayFab.ClientModels;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;

public class ClassSeparatedLeaderboard : MonoBehaviour
{
	public LocalizeStringEvent localizeStringEvent;

	public TextMeshProUGUI titleText;

	public LeaderboardScrollView scrollView;

	public LeaderboardCell userCell;

	public int playerRank = -1;

	private TimeSpan resetTime = TimeSpan.Zero;

	public string resetTimeText = "";

	private void UpdateResetTimeText()
	{
		// v3.10 bug: each refresh destructively subtracts a minute from resetTime instead of recomputing it.
		resetTime = resetTime.Subtract(TimeSpan.FromMinutes(1.0));
		resetTimeText = string.Format("{0:F0}h{1:00}m", resetTime.TotalHours, resetTime.Minutes);
		playerRank = Inventory.PlayerRank;
		localizeStringEvent.RefreshString();
	}

	public void UpdateLeaderBoard()
	{
		PlayFabLeaderboard.GetClassSeparatedLeaderBoard(Inventory.PlayerRank, delegate(GetLeaderboardResult res)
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
		});
		PlayFabLeaderboard.GetClassSeparatedPlayerRanking(delegate(PlayerLeaderboardEntry x)
		{
			userCell.UpdateContent(x);
		});
	}
}
