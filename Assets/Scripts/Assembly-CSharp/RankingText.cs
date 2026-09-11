using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.UI;

public class RankingText : MonoBehaviour
{
	public Text text;

	public void UpdateRankingText()
	{
		PlayFabLeaderboard.GetEndlessPlayerRanking(delegate(PlayerLeaderboardEntry x)
		{
			if (!this || text == null) return;
			text.text = x == null ? "—" : string.Format("#{0}", x.Position + 1);
		});
	}
}
