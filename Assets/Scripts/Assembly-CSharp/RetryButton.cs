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

		if (AdController.AddInterstitialAdPoint(1f))
		{
			return;
		}
		// In-place restart only handles seed stages.
		if (GamePlayManager.IsEndlessSelected)
		{
			UIManager.Instance.PrepareLevel();
			return;
		}
		GamePlayManager.SetNextRandomLevel();
		GamePlayManager.Instance.StartSeedLevelWithoutLoadScene();
	}
}
