using UnityEngine;
using UnityEngine.Serialization;

[DefaultExecutionOrder(10000)]
public class TitleManager : MonoBehaviour
{
	public static TitleManager Instance;

	private static int TitleCount;

	[FormerlySerializedAs("TitleCamera")]
	public TitleCameraScript titleCamera;

	public static bool IsShowLottery;

	public LotteryManager lotteryManager;

	private void Start()
	{
		Instance = this;

		TitleCount = PlayerPrefs.GetInt("TitleCount", 0);
		if (TitleCount == 0)
		{
			// First launch relaxes the ad threshold from the 2.5f set in AdController's cctor.
			AdController.ShowAdPoint = 10f;
		}

		TitleCount++;
		PlayerPrefs.SetInt("TitleCount", TitleCount);

		if (IsShowLottery)
		{
			ShowLottery();
		}
		else
		{
			ShowGorilla();
		}
		IsShowLottery = false;
	}

	public void ShowLottery()
	{
		titleCamera.MoveToLottery();
		lotteryManager.OpenCurrentMachine();
	}

	public void ShowGorilla()
	{
		IsShowLottery = false;
		titleCamera.MoveToGorilla();
	}
}
