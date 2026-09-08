using EasyMobile;
using UnityEngine;

public class AchievementManager
{
	public static AchievementManager Instance = new AchievementManager();

	private int _playCount;

	private AchievementManager()
	{
		_playCount = PlayerPrefs.GetInt("PlayCount");
	}

	public void SendSkin()
	{
		int havingCharacterCount = GorillaSkinManager.HavingCharacterCount;
		GameServices.ReportAchievementProgress("Hobbyist", havingCharacterCount * 20f, null);
		GameServices.ReportAchievementProgress("Accumulator", havingCharacterCount * 10f, null);
		GameServices.ReportAchievementProgress("Exhibitionist", havingCharacterCount * 5f, null);
	}

	public void SendPlay()
	{
		_playCount++;
		PlayerPrefs.SetInt("PlayCount", _playCount);
		GameServices.ReportAchievementProgress("Chimp", _playCount * 5f, null);
		GameServices.ReportAchievementProgress("Orangutan", _playCount * 2f, null);
		GameServices.ReportAchievementProgress("Gorilla", (float)_playCount, null);
	}
}
