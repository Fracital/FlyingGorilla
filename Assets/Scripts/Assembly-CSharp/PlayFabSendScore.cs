using UnityEngine;

public class PlayFabSendScore
{
	public static void PostEndlessModeScore(int score)
	{
		RankedApi.Instance.PostEndlessScore(score);
	}

	public static void PostSlotMachineLevel(int lv)
	{
		RankedApi.Instance.PostSlotLevel(lv);
	}

	public static void PostLevelModeResult(int level)
	{
		RankedApi.Instance.PostLevelClear(level);
	}
}
