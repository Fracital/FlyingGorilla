using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class MainButtonsView : UIView
{
	private const float RunStatePollSeconds = 2f;
	public Button retryButton;

	public LevelStartButton levelButton;

	public Button endlessButton;

	[FormerlySerializedAs("gameMode")]
	public GameModeSelectSwitch gameModeSwitch;

	private void Start()
	{
		GamePlayManager.OnGameOver.AddListener(delegate
		{
			DOVirtual.DelayedCall(0.1f, SetUI);
		});
		GamePlayManager.OnLevelCleared.AddListener(delegate(int lv)
		{
			DOVirtual.DelayedCall(0.1f, SetUI);
		});
		GameController.OnGameStateChanged.AddListener(delegate(MainState state)
		{
			if (GameController.CurrentState == MainState.Title)
			{
				DOVirtual.DelayedCall(0.5f, SetUI);
			}
		});
		SetUI();
	}

	private void OnEnable()
	{
		RankedApi.AccountChanged += SetUI;
		StartCoroutine(PollRunState());
	}

	private void OnDisable()
	{
		RankedApi.AccountChanged -= SetUI;
	}

	private IEnumerator PollRunState()
	{
		while (isActiveAndEnabled)
		{
			bool complete = false;
			RankedApi.Instance.RefreshAccountState(delegate { complete = true; });
			while (!complete && isActiveAndEnabled) yield return null;
			yield return new WaitForSecondsRealtime(RunStatePollSeconds);
		}
	}

	public void SetGameMode(bool isLevelMode)
	{
		print("bp:" + BananaRushValue.Percent.ToString());
		if (BananaRushValue.Percent >= 100f && isLevelMode)
		{
			ShowBananaRushButton();
			return;
		}
		bool needsRetry = (isLevelMode ? (GamePlayManager.StageLevel > 0) : (GamePlayManager.StageLevel == 0));
		if (GameController.CurrentState == MainState.InGame && needsRetry)
		{
			ShowRetryButton();
			return;
		}
		if (isLevelMode)
		{
			ShowLevelModeButton();
		}
		else
		{
			ShowEndlessModeButton();
		}
	}

	private void ShowBananaRushButton()
	{
		endlessButton.gameObject.SetActive(false);
		levelButton.gameObject.SetActive(true);
		retryButton.gameObject.SetActive(false);
		levelButton.SetBananaRushMode();
	}

	private void ShowLevelModeButton()
	{
		endlessButton.gameObject.SetActive(false);
		levelButton.gameObject.SetActive(true);
		retryButton.gameObject.SetActive(false);
		levelButton.SetLevelMode();
	}

	private void ShowEndlessModeButton()
	{
		endlessButton.gameObject.SetActive(true);
		levelButton.gameObject.SetActive(false);
		retryButton.gameObject.SetActive(false);
	}

	private void ShowRetryButton()
	{
		endlessButton.gameObject.SetActive(false);
		levelButton.gameObject.SetActive(false);
		retryButton.gameObject.SetActive(true);
	}

	public void SetUI()
	{
		SetGameMode(gameModeSwitch.toggleSwitch.isRight);
		bool canPlay = !GamePlayManager.ProgressPending && !RankedApi.Instance.RunActive;
		if (levelButton.button != null) levelButton.button.interactable = canPlay;
		endlessButton.interactable = canPlay;
		retryButton.interactable = canPlay;
	}
}
