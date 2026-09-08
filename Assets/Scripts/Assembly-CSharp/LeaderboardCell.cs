using FancyScrollView;
using PlayFab.ClientModels;
using UnityEngine;
using UnityEngine.UI;

public class LeaderboardCell : FancyCell<PlayerLeaderboardEntry, Context>
{
	[SerializeField]
	private Text placementText;

	[SerializeField]
	private Text userNameText;

	[SerializeField]
	private Text scoreText;

	public RectTransform rectTransform;

	public float topPosition;

	public float bottomPosition;

	private float currentPosition;

	private void Start()
	{
	}

	public override void UpdateContent(PlayerLeaderboardEntry leaderboardData)
	{
		if (leaderboardData == null)
		{
			leaderboardData = new PlayerLeaderboardEntry();
		}
		placementText.text = string.Format("{0}", leaderboardData.Position + 1);
		userNameText.text = leaderboardData.DisplayName ?? "";
		scoreText.text = string.Format("{0}", leaderboardData.StatValue);
	}

	public override void UpdatePosition(float position)
	{
		currentPosition = position;
		rectTransform.anchoredPosition = Vector3.up * (topPosition + Mathf.Clamp01(position) * (bottomPosition - topPosition));
	}

	private void OnEnable()
	{
		UpdatePosition(currentPosition);
	}
}
