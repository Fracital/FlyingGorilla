using UnityEngine;

public static class BananaRushValue
{
	private static bool _isInitialized;

	public static float Percent { get; private set; }

	public static void Initialize()
	{
		if (!_isInitialized)
		{
			_isInitialized = true;
			Percent = PlayerPrefs.GetFloat("BananaRushPercent", 0f);
			GamePlayManager.OnLevelCleared.AddListener(delegate(int _)
			{
				Percent += Random.Range(0, 40);
				if (Percent >= 100f)
				{
					Percent = 100f;
				}
				PlayerPrefs.SetFloat("BananaRushPercent", Percent);
			});
		}
	}

	public static void StartBananaRush()
	{
		Percent = 0f;
		PlayerPrefs.SetFloat("BananaRushPercent", Percent);
	}
}
