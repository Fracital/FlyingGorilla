using UnityEngine;

public static class Score
{
	private static float _earnedScore;

	public static float BoostRate;

	public static float BestScore;

	public static FloatUnityEvent OnScoreChanged = new FloatUnityEvent();

	static Score()
	{
		// Migrates the pre-"BestScore2" key, which stored the score scaled by 100.
		BestScore = PlayerPrefs.GetFloat("BestScore2", PlayerPrefs.GetFloat("BestScore") / 100f);
	}

	public static float GetScore()
	{
		return _earnedScore;
	}

	public static string GetScoreString()
	{
		return string.Format("{0:f0}", _earnedScore);
	}

	public static void ResetScore()
	{
		_earnedScore = 0f;
	}

	public static void Earn(float value)
	{
		_earnedScore += (BoostRate + 1f) * value;
		OnScoreChanged.Invoke(_earnedScore);
	}

	public static bool SetBestScore()
	{
		if (!IsBestScore())
		{
			return false;
		}
		BestScore = _earnedScore;
		PlayerPrefs.SetFloat("BestScore2", _earnedScore);
		return true;
	}

	public static bool IsBestScore()
	{
		return _earnedScore >= BestScore;
	}
}
