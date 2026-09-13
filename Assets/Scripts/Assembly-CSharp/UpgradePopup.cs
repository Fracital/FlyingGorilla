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
		Hide();
	}

	public void TryUpgrade()
	{
		HidePopup();
		if (targetData == null)
		{
			return;
		}
		RankedApi.Instance.UpgradeSkin(targetData.Id, delegate(RankedApi.SkinUpgradeResponse reply, string failure)
		{
			if (failure != null || reply == null)
			{
				PopupUI.ShowToast(failure ?? "Communication error.");
				return;
			}
			upgradeManager.ShowResult(reply.success, reply.old_level, reply.new_level);
		});
	}

	private void SetUpgradePopup()
	{
		// The rewarded-ad boost is retired, so this button stays hidden.
		rewardedAdButton.SetActive(false);
		float percent = 50f / targetData.Level + 50f;
		percentText.text = string.Format("{0:F1}%", percent);
		percentText.color = Color.white;
		costText.text = string.Format("Exp {0}", targetData.LevelUpCandyCost());
	}
}
