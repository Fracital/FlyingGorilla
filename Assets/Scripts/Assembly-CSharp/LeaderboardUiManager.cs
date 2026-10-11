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
	private int requestVersion;

	private void OnEnable()
	{
		RankedApi.AccountChanged += HandleAccountChanged;
	}

	private void OnDisable()
	{
		RankedApi.AccountChanged -= HandleAccountChanged;
		requestVersion++;
	}

	private void HandleAccountChanged()
	{
		if (isActiveAndEnabled && !string.IsNullOrEmpty(currentLeaderboardName))
			UpdateLeaderBoard(currentLeaderboardName);
	}

	private void Start()
	{
	}

	public void ShowClassSeparatedLeaderboard()
	{
		ShowLeaderboard(string.Format("EndlessModeScore{0}", Inventory.PlayerRank));
	}

	public void ShowSelectedModeLeaderboard()
	{
		ShowLeaderboard(PlayFabLeaderboard.SelectedModeBoard());
	}

	public void ShowLeaderboard(string leaderboardName)
	{
		if (!uiView)
		{
			uiView = GetComponent<UIView>();
		}
		uiView.Show();
		currentLeaderboardName = leaderboardName;
		UpdateUiStyle(currentLeaderboardName);
		UpdateLeaderBoard(currentLeaderboardName);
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
		int version = ++requestVersion;
		userCell.UpdateContent(null);
		scrollView.UpdateData(new List<PlayerLeaderboardEntry>());
		PlayFabLeaderboard.FetchLeaderboard(delegate(GetLeaderboardResult result)
		{
			if (this && isActiveAndEnabled && version == requestVersion && currentLeaderboardName == leaderboardName) GetLeaderboardResult(result);
		}, leaderboardName);
		PlayFabLeaderboard.FetchPlayerRanking(delegate(PlayerLeaderboardEntry result)
		{
			if (this && isActiveAndEnabled && version == requestVersion && currentLeaderboardName == leaderboardName) GetPlayerRankingResult(result);
		}, leaderboardName);
	}

	private void GetLeaderboardResult(GetLeaderboardResult res)
	{
		scrollView.UpdateData(res.Leaderboard);
		if (res.Leaderboard.Count > 0) scrollView.SelectCell(0);
		if (currentLeaderboardName == "LevelMode" || !res.NextReset.HasValue) return;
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
