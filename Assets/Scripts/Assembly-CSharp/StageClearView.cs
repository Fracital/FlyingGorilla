using DG.Tweening;
using EasyMobile;
using GR_InfiniCoin;
using UnityEngine;
using UnityEngine.UI;

public class StageClearView : UIView
{
	public Text levelText;

	public Text bananaRushCompleteText;

	public AudioClip cheerVoice;

	public int level;

	public UIView gamePlayView;

	public UIView mainView;

	public UIView tabView;

	public BananaRushUi bananaRushUi;

	public EarnMultiplier earnMultiplier;

	private string levelTextTemplate;

	private new void Awake()
	{
		GamePlayManager.OnLevelCleared.AddListener(delegate(int _)
		{
			DOVirtual.DelayedCall(0.3f, delegate
			{
				if (GamePlayManager.CurrentState == GameState.LevelClear)
				{
					ShowLevelClearUi();
				}
			});
		});
		base.Awake();
	}

	public void ShowLevelClearUi()
	{
		level = GamePlayManager.StageLevel;
		gamePlayView.Hide();
		AudioManager.PlayOneShot(cheerVoice);
		Show();
		bananaRushCompleteText.enabled = false;
		earnMultiplier.gameObject.SetActive(false);
		ShowNextLevelPanel();
	}

	public void ShowNextLevelPanel()
	{
		if (level >= 1)
		{
			bananaRushUi.gameObject.SetActive(true);
			levelText.enabled = true;
			if (levelText.text.Contains("{}") || levelText.text.Contains("{stageClearView.level}"))
			{
				levelTextTemplate = levelText.text;
			}
			if (string.IsNullOrEmpty(levelTextTemplate))
			{
				levelTextTemplate = "Level {}\nCompleted!";
			}
			string levelValue = level.ToString(System.Globalization.CultureInfo.InvariantCulture);
			levelText.text = levelTextTemplate
				.Replace("{stageClearView.level}", levelValue)
				.Replace("{}", levelValue);
			bananaRushCompleteText.enabled = false;
		}
		if (level == -1)
		{
			levelText.enabled = false;
			bananaRushCompleteText.enabled = true;
		}
		// The dimming overlay lives under mainView, so re-showing mainView can bring it back.
		if (UIManager.Instance != null && UIManager.Instance.gameOverViewOverlay != null)
		{
			UIManager.Instance.gameOverViewOverlay.Hide();
		}
		mainView.Show();
		tabView.Show();
	}
}
