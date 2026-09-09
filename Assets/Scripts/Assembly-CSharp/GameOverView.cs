using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

public class GameOverView : UIView
{
	public GameObject congratuateText;

	public LocalizedString failed;

	public Text gameOverBestScoreText;

	public Text gameOverScoreText;

	public Text rankingText;

	public LocalizedString congratulationMessage;
	private int rankingRequestVersion;

	private void Start()
	{
		GamePlayManager.OnGameOver.AddListener(ShowGameOver);
		ShowGameOver();
	}

	public void ShowGameOver()
	{
		int version = ++rankingRequestVersion;
		if (GamePlayManager.StageLevel != 0)
		{
			gameOverScoreText.text = LocalizationSafe.Get(failed);
			gameOverBestScoreText.text = "";
			congratuateText.SetActive(false);
			return;
		}
		gameOverScoreText.text = Score.GetScoreString();
		gameOverBestScoreText.text = string.Format("BEST:{0:f0}", Score.BestScore);
		bool flag = Score.IsBestScore();
		congratuateText.SetActive(flag);
		if (flag)
		{
			PopupUI.ShowToast(LocalizationSafe.Get(congratulationMessage) + "! Best Score!");
		}
		rankingText.text = "—";
		PlayFabLeaderboard.GetEndlessPlayerRanking(x =>
		{
			if (this && gameObject.activeInHierarchy && version == rankingRequestVersion
				&& GamePlayManager.StageLevel == 0 && GamePlayManager.CurrentState == GameState.GameOver)
				rankingText.text = x == null ? "—" : (x.Position + 1).ToString();
		});
	}
}
