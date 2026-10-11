using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.UI;

public class RankingText : MonoBehaviour
{
	public Text text;

	private int requestVersion;

	public void UpdateRankingText()
	{
		int version = ++requestVersion;
		if (text != null) text.text = "—";
		PlayFabLeaderboard.FetchPlayerRanking(delegate(PlayerLeaderboardEntry x)
		{
			if (!this || text == null || version != requestVersion) return;
			text.text = x == null ? "—" : string.Format("#{0}", x.Position + 1);
		}, PlayFabLeaderboard.SelectedModeBoard());
	}
}
