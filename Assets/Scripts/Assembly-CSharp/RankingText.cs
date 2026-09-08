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
			text.text = string.Format("#{0}", x.Position + 1);
		});
	}
}
