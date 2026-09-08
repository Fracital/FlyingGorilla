using DG.Tweening;
using EasyMobile;
using GR_InfiniCoin;
using TMPro;
using UnityEngine;

public class EarnMultiplier : MonoBehaviour
{
	[SerializeField]
	private RectTransform arrowImage;

	[SerializeField]
	private TextMeshProUGUI earnGoldText;

	[SerializeField]
	private StageClearView stageClearView;

	private string[] multipliedEarns;

	private InfiniCoin[] earns;

	private bool isMoving;

	private int selected;

	public void Initialize(InfiniCoin earn)
	{
		earns = new InfiniCoin[4];
		multipliedEarns = new string[4];
		earns[0] = 10.0 * earn;
		earns[1] = 4.0 * earn;
		earns[2] = 3.0 * earn;
		earns[3] = 2.0 * earn;
		for (int i = 0; i < earns.Length; i++)
		{
			multipliedEarns[i] = string.Format("{0}", earns[i]);
		}
		isMoving = true;
	}

	public void StopArrow()
	{
		if (Advertising.IsRewardedAdReady())
		{
			if (isMoving)
			{
				isMoving = false;
				DOVirtual.DelayedCall(0.2f, delegate
				{
					// v3.10 bug: the handler is added on every ad show and never removed, so rewards stack up across retries.
					Advertising.RewardedAdCompleted += delegate(RewardedAdNetwork network, AdPlacement placement)
					{
						Inventory.Gold.Earn(earns[selected]);
						gameObject.SetActive(false);
						stageClearView.ShowNextLevelPanel();
						AdController.ResetAdPoint();
					};
					Advertising.ShowRewardedAd(AdPlacement.LevelComplete);
				});
				// v3.10 bug: this fires 0.5s later regardless of the ad result, closing the panel while the ad is still up.
				DOVirtual.DelayedCall(0.5f, delegate
				{
					gameObject.SetActive(false);
					stageClearView.ShowNextLevelPanel();
				});
			}
		}
		else if (isMoving)
		{
			isMoving = false;
			gameObject.SetActive(false);
			stageClearView.ShowNextLevelPanel();
		}
	}

	public void NoThanks()
	{
		if (isMoving)
		{
			isMoving = false;
			gameObject.SetActive(false);
			stageClearView.ShowNextLevelPanel();
		}
	}

	private void Update()
	{
		if (isMoving)
		{
			float x = Mathf.Cos(Time.time * 2f) * 140f;
			selected = Mathf.FloorToInt(Mathf.Min((Mathf.Abs(x) + 20f) / 40f, 3.99f));
			arrowImage.anchoredPosition = new Vector2(x, arrowImage.anchoredPosition.y);
			earnGoldText.text = multipliedEarns[selected];
		}
	}
}
