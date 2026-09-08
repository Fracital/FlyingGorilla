using EasyMobile;
using GR_InfiniCoin;
using UnityEngine;
using UnityEngine.Analytics;
using UnityEngine.Localization;
using UnityEngine.Localization.SmartFormat.PersistentVariables;
using UnityEngine.UI;

public class LotteryView : UIView
{
	public static LotteryView Instance;

	[SerializeField]
	private LocalizedString purchaseLotteryEfficientPopupTitle;

	[SerializeField]
	private LocalizedString purchaseLotteryEfficientPopupMessage;

	[SerializeField]
	private LocalizedString rewardedLotteryEfficientPopupMessage;

	[SerializeField]
	private LocalizedString levelUp;

	[SerializeField]
	private LocalizedString no;

	[SerializeField]
	private LocalizedString free;

	public AudioSource audioSource;

	public AudioClip ResisterSound;

	public Text levelUpCostText;

	public Text tryCostText;

	public Button backButton;

	public GameObject NextMachineButton;

	public GameObject PreviousMachineButton;

	public PayoutCell[] cells;

	public GameObject lotteryMachineUi;

	public GameObject slotMachineUi;

	private void OnEnable()
	{
		Instance = this;
		Inventory.BananaValue.OnEarn.AddListener(delegate(InfiniCoin x)
		{
			ResetUI();
		});
	}

	private void OnDisable()
	{
		// v3.10 bug: a distinct lambda instance is passed here, so the OnEnable listener is never actually removed.
		Inventory.BananaValue.OnEarn.RemoveListener(delegate(InfiniCoin x)
		{
			ResetUI();
		});
	}

	protected override void Awake()
	{
		Instance = this;
		base.Awake();
	}

	public void ShowSlotUi()
	{
		slotMachineUi.SetActive(true);
		lotteryMachineUi.SetActive(false);
	}

	public void ShowLotteryUi()
	{
		slotMachineUi.SetActive(false);
		lotteryMachineUi.SetActive(true);
	}

	public void BuyLotteryEfficient()
	{
		if (!IsLotteryEfficientLevelupRewarded())
		{
			if (LotteryWheel.Instance.BuyLotteryEfficiency(false))
			{
				audioSource.PlayOneShot(ResisterSound);
			}
			ResetUI();
			return;
		}
		Advertising.RewardedAdCompleted += OnRewardedAdFinish;
		Advertising.ShowRewardedAd();
		AnalyticsEvent.AdStart(true);
		ResetUI();
	}

	private bool IsLotteryEfficientLevelupRewarded()
	{
		if (!LotteryWheel.Instance)
		{
			return false;
		}
		bool flag = Advertising.IsRewardedAdReady();
		return flag && LotteryWheel.Instance.LotteryEfficiency % 3 == 0 && !RemoveAds.IsHaving();
	}

	private void OnRewardedAdFinish(RewardedAdNetwork ran, AdPlacement ap)
	{
		LotteryWheel.Instance.BuyLotteryEfficiency(true);
		audioSource.PlayOneShot(ResisterSound);
		ResetUI();
		AnalyticsEvent.AdComplete(true);
	}

	public void ShowPurchasePopUp()
	{
		bool flag = IsLotteryEfficientLevelupRewarded();
		string value = LotteryWheel.Instance.GetLevelUpEfficiencyCost().ToString();
		if (purchaseLotteryEfficientPopupMessage.Keys.Contains("cost"))
		{
			print("find cost key");
			purchaseLotteryEfficientPopupMessage.Remove("cost");
			purchaseLotteryEfficientPopupMessage["cost"] = new StringVariable
			{
				Value = value
			};
		}
		else
		{
			purchaseLotteryEfficientPopupMessage.Add("cost", new StringVariable
			{
				Value = value
			});
		}
		PopupUI.ShowPopup(LocalizationSafe.Get(purchaseLotteryEfficientPopupTitle), LocalizationSafe.Get((flag ? rewardedLotteryEfficientPopupMessage : purchaseLotteryEfficientPopupMessage)), new string[2]
		{
			LocalizationSafe.Get(levelUp),
			LocalizationSafe.Get(no)
		}).AddListener(delegate(int i)
		{
			if (i == 0)
			{
				BuyLotteryEfficient();
			}
		});
		if (flag)
		{
			AnalyticsEvent.AdOffer(true);
		}
	}

	public void ResetUI()
	{
		NextMachineButton.SetActive(LotteryManager.IsHavingMachine(LotteryManager.CurrentMachineGrade + 1));
		PreviousMachineButton.SetActive(LotteryManager.IsHavingMachine(LotteryManager.CurrentMachineGrade - 1));
		levelUpCostText.text = (IsLotteryEfficientLevelupRewarded() ? LocalizationSafe.Get(free) : LotteryManager.LevelUpCostText());
		tryCostText.text = LotteryManager.TryCostText();
	}

	public void OpenNextMachine()
	{
		LotteryManager.OpenNextMachine();
	}

	public void OpenPreviousMachine()
	{
		LotteryManager.OpenPreviousMachine();
	}

	public void PlayMachine()
	{
		LotteryManager.PlayMachine();
	}
}
