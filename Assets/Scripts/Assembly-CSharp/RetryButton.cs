using UnityEngine;

public class RetryButton : MonoBehaviour
{
	public void Retry()
	{
		if (GamePlayManager.CurrentState != GameState.LevelClear)
		{
			UIManager.Instance.PrepareLevel();
			return;
		}

		if (!AdController.AddInterstitialAdPoint(1f))
		{
			GamePlayManager.SetNextRandomLevel();
			GamePlayManager.Instance.StartSeedLevelWithoutLoadScene();
		}
	}
}
