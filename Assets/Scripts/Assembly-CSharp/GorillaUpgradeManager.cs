using DG.Tweening;
using MoreMountains.Feedbacks;
using UnityEngine;

public class GorillaUpgradeManager : MonoBehaviour
{
	public GameObject successEffect;

	public GameObject failedEffect;

	public CanvasGroup gorillaSkinSelectGroup;

	public CanvasGroup resultPanelPopupGroup;

	public UpgradeResultPanel upgradeResultPanel;

	public GorillaSkinSelectView gorillaSkinSelectView;

	public MMFeedbacks mmFeedback;

	[SerializeField]
	private AudioClip successSound;

	[SerializeField]
	private AudioClip failedSound;

	public void ShowResult(bool isSuccess, int oldLevel, int newLevel)
	{
		mmFeedback.PlayFeedbacks();
		DOVirtual.DelayedCall(1f, delegate
		{
			successEffect.SetActive(isSuccess);
			failedEffect.SetActive(!isSuccess);
			AudioManager.PlayOneShot(isSuccess ? successSound : failedSound);
			SetCanvasActive(gorillaSkinSelectGroup, isActive: false);
			SetCanvasActive(resultPanelPopupGroup, isActive: true);
			upgradeResultPanel.ShowPanel(isSuccess, oldLevel, newLevel);
		});
	}

	private void SetCanvasActive(CanvasGroup target, bool isActive)
	{
		target.alpha = (isActive ? 0f : 1f);
		target.DOFade(isActive ? 1f : 0f, 0.3f);
		target.interactable = isActive;
		target.blocksRaycasts = isActive;
	}

	public void CloseUpgradeResultPanel()
	{
		SetCanvasActive(gorillaSkinSelectGroup, isActive: true);
		SetCanvasActive(resultPanelPopupGroup, isActive: false);
		successEffect.SetActive(false);
		failedEffect.SetActive(false);
		gorillaSkinSelectView.UpdateGorillaSkinSelectUi();
	}
}
