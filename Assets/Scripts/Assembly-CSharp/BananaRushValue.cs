using UnityEngine;

public static class BananaRushValue
{
	private static bool _isInitialized;

	public static float Percent { get; private set; }

	// Banana Rush has no validated run, so GorillaEye never counts its pickups.
	public static int Pickups { get; private set; }

	public static void CountPickup()
	{
		if (GamePlayManager.StageLevel == -1) Pickups++;
	}

	public static void ResetPickups()
	{
		Pickups = 0;
	}

	public static void Initialize()
	{
		if (!_isInitialized)
		{
			_isInitialized = true;
			Percent = PlayerPrefs.GetFloat("BananaRushPercent", 0f);
			GamePlayManager.OnLevelCleared.AddListener(delegate(int level)
			{
				// Only ranked clears charge the meter. Banana Rush clears at -1, so
				// counting it refills the meter the rush just spent.
				if (level < 1) return;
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
