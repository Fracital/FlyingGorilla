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
			if (r != 0)
			{
				ranking.SetActive(false);
			}
			else
			{
				ranking.SetActive(GameController.CurrentState == MainState.Title);
			}
		});
		toggleSwitch.SetToggle(PlayerPrefs.GetInt("SelectBoxGameMode", 1) == 1, 1f);
	}

	private void ChangeGameMode(bool isLevelMode)
	{
		PlayerPrefs.SetInt("SelectBoxGameMode", isLevelMode ? 1 : 0);
		mainButtonsView.SetGameMode(isLevelMode);
	}
}
