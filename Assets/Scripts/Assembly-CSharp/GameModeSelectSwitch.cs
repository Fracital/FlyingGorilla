using UnityEngine;

[DefaultExecutionOrder(-100)]
public class GameModeSelectSwitch : MonoBehaviour
{
	public ToggleSwitch toggleSwitch;

	public GameObject ranking;

	public MainButtonsView mainButtonsView;

	private void Start()
	{
		toggleSwitch.onToggleChanged.AddListener(delegate(int r)
		{
			ChangeGameMode(r == 1);
			ranking.SetActive(GameController.CurrentState == MainState.Title);
			RankingText rankingText = ranking.GetComponentInChildren<RankingText>(true);
			// Before login the PlayFabAuth hook refreshes it; fetching here would race account setup.
			if (rankingText != null && RankedApi.Instance != null && RankedApi.Instance.CurrentPlayer != null) rankingText.UpdateRankingText();
		});
		toggleSwitch.SetToggle(PlayerPrefs.GetInt("SelectBoxGameMode", 1) == 1, 1f);
	}

	private void ChangeGameMode(bool isLevelMode)
	{
		PlayerPrefs.SetInt("SelectBoxGameMode", isLevelMode ? 1 : 0);
		mainButtonsView.SetGameMode(isLevelMode);
	}
}
