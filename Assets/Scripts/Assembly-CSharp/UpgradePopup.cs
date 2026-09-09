using EasyMobile;
using TMPro;
using UnityEngine;

public class UpgradePopup : UIView
{
	public GorillaUpgradeManager upgradeManager;

	public TextMeshProUGUI percentText;

	public TextMeshProUGUI costText;

	public GameObject rewardedAdButton;

	[SerializeField]
	private ObjectScrollView gorillaScroll;

	private GorillaData targetData;

	private bool rewardedAdWatched;

	private void OnEnable()
	{
		// OnEnable also fires during scene load, before the skin scroll has a selection.
		int selectedId = ((SkinSelectManager.Instance != null) ? SkinSelectManager.Instance.selectedCharacterId : GorillaSkinManager.SelectedCharacterId);
		targetData = GorillaSkinManager.FindDataById(selectedId);
		if (targetData == null)
		{
			return;
		}
		if (targetData.LevelUpCandyCost() <= targetData.Candy)
		{
			SetUpgradePopup();
			gorillaScroll.scrollLocked = true;
			Advertising.RewardedAdCompleted += RewardedAdCompletedHandler;
			Advertising.RewardedAdSkipped += RewardedAdSkippedHandler;
		}
		else
		{
			// v3.10 ships an unlocalized placeholder toast string here.
			PopupUI.ShowToast("x");
		}
	}

	private void HidePopup()
	{
		gorillaScroll.scrollLocked = false;
		Advertising.RewardedAdCompleted -= RewardedAdCompletedHandler;
		Advertising.RewardedAdSkipped -= RewardedAdSkippedHandler;
		Hide();
	}

	private void RewardedAdCompletedHandler(RewardedAdNetwork network, AdPlacement location)
	{
		rewardedAdWatched = true;
		SetUpgradePopup();
	}

	private void RewardedAdSkippedHandler(RewardedAdNetwork network, AdPlacement location)
	{
		PopupUI.ShowToast("Rewarded ad was skipped. You are not rewarded.");
	}

	public void TryUpgrade()
	{
		HidePopup();
		if (targetData == null)
		{
			return;
		}
		int oldLevel = targetData.Level;
		// v3.10 passes isPayCost: false, so the candy cost is never charged.
		bool isSuccess = targetData.TryLevelUp(false, rewardedAdWatched);
		upgradeManager.ShowResult(isSuccess, oldLevel, targetData.Level);
	}

	public void RewardedPercentUp()
	{
		Advertising.ShowRewardedAd();
	}

	private void SetUpgradePopup()
	{
		rewardedAdButton.SetActive(Advertising.IsRewardedAdReady() && !rewardedAdWatched);
		float percent = 50f / targetData.Level + 50f;
		if (rewardedAdWatched)
		{
			percent = Mathf.Clamp(percent + 25f, 0f, 100f);
		}
		percentText.text = string.Format("{0:F1}%", percent);
		percentText.color = (rewardedAdWatched ? Color.red : Color.white);
		costText.text = string.Format("Exp {0}", targetData.LevelUpCandyCost());
	}
}
