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
		int stageLevel = GamePlayManager.StageLevel;
		if (stageLevel != 0)
		{
			gameOverScoreText.text = LocalizationSafe.Get(failed);
			gameOverBestScoreText.text = "";
			congratuateText.SetActive(false);
		}
		else
		{
			gameOverScoreText.text = Score.GetScoreString();
			gameOverBestScoreText.text = string.Format("BEST:{0:f0}", Score.BestScore);
			bool flag = Score.IsBestScore();
			congratuateText.SetActive(flag);
			if (flag)
			{
				PopupUI.ShowToast(LocalizationSafe.Get(congratulationMessage) + "! Best Score!");
			}
		}
		rankingText.text = "—";
		PlayFabLeaderboard.FetchPlayerRanking(x =>
		{
			if (this && gameObject.activeInHierarchy && version == rankingRequestVersion
				&& GamePlayManager.StageLevel == stageLevel && GamePlayManager.CurrentState == GameState.GameOver)
				rankingText.text = x == null ? "—" : (x.Position + 1).ToString();
		}, stageLevel == 0 ? "EndlessModeScore" : "LevelMode");
	}
}
