using UnityEngine;

public class ScoreGetter : IGorillaGetter
{
	private int requiredScore;

	public ScoreGetter(int requiredValue)
	{
		requiredScore = requiredValue;
	}

	public GorillaGetWay GetWay()
	{
		return GorillaGetWay.Score;
	}

	public string GetWayText()
	{
		return string.Format("Score {0}", requiredScore);
	}

	public bool CheckMeetRequirementToGet()
	{
		return Mathf.Max(Score.BestScore, Score.GetScore()) >= (float)requiredScore;
	}
}
