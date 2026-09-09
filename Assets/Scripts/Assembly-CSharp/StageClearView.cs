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

	private new void Awake()
	{
		GamePlayManager.OnLevelCleared.AddListener(delegate(int _)
		{
			DOVirtual.DelayedCall(0.3f, delegate
			{
				ShowLevelClearUi();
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
		bool isRewardedAdReady = Advertising.IsRewardedAdReady();
		InfiniCoin earn = Inventory.Gold.Value - GamePlayManager.startGold;
		// Non-short-circuit &: binary calls op_GreaterThanOrEqual unconditionally.
		if (isRewardedAdReady & earn >= 1)
		{
			levelText.enabled = level > 0;
			bananaRushCompleteText.enabled = level == -1;
			earnMultiplier.gameObject.SetActive(true);
			earnMultiplier.Initialize(earn);
		}
		else
		{
			earnMultiplier.gameObject.SetActive(false);
			ShowNextLevelPanel();
		}
	}

	public void ShowNextLevelPanel()
	{
		if (level >= 1)
		{
			bananaRushUi.gameObject.SetActive(true);
			levelText.enabled = true;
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
