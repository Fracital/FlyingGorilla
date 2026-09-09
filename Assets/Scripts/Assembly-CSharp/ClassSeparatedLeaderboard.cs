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
	private DateTime? nextReset;

	public string resetTimeText = "";

	private void UpdateResetTimeText()
	{
		resetTime = nextReset.HasValue ? nextReset.Value - DateTime.UtcNow : TimeSpan.Zero;
		if (resetTime < TimeSpan.Zero) resetTime = TimeSpan.Zero;
		resetTimeText = nextReset.HasValue ? string.Format("{0:F0}h{1:00}m", resetTime.TotalHours, resetTime.Minutes) : "—";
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
			nextReset = res.NextReset;
			UpdateResetTimeText();
		});
		PlayFabLeaderboard.GetClassSeparatedPlayerRanking(delegate(PlayerLeaderboardEntry x)
		{
			userCell.UpdateContent(x);
		});
	}
}
