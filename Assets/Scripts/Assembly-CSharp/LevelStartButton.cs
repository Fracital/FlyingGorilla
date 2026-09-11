using UnityEngine;
using UnityEngine.UI;

public class LevelStartButton : MonoBehaviour
{
	[HideInInspector]
	public Button button;

	public Text levelStartButtonText;

	public Image bananaRushIcon;

	private bool _starting;

	private void Awake()
	{
		button = GetComponent<Button>();
	}

	public void SetBananaRushMode()
	{
		levelStartButtonText.gameObject.SetActive(false);
		bananaRushIcon.gameObject.SetActive(true);
	}

	public void SetLevelMode()
	{
		levelStartButtonText.gameObject.SetActive(true);
		bananaRushIcon.gameObject.SetActive(false);
		RefreshLevelLabel();
	}

	private void OnEnable()
	{
		RankedApi.AccountChanged += RefreshLevelLabel;
		RefreshLevelLabel();
	}

	private void OnDisable()
	{
		RankedApi.AccountChanged -= RefreshLevelLabel;
	}

	private void RefreshLevelLabel()
	{
		if (!this || levelStartButtonText == null || !levelStartButtonText.gameObject.activeSelf)
		{
			return;
		}
		// Progress is server-owned, so show nothing rather than a stale local guess.
		levelStartButtonText.text = GamePlayManager.ProgressPending
			? "..."
			: (GamePlayManager.GetClearedLevel() + 1).ToString();
	}

	public void StartLevel()
	{
		if (_starting)
		{
			return;
		}
		_starting = true;
		GamePlayManager.SetNextRandomLevel();
		// PrepareLevel owns the run request for every level-mode entry point.
		UIManager.Instance.PrepareLevel();
		_starting = false;
	}
}
