using DG.Tweening;
using EasyMobile;
using GR_InfiniCoin;
using Pinbit.SlotMachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;

public class SlotChest : MonoBehaviour, IPointerClickHandler, IEventSystemHandler
{
	public Material[] materials;

	[SerializeField]
	private LocalizedString title;

	[SerializeField]
	private LocalizedString openChestWithRewardedAdMessage;

	[SerializeField]
	private LocalizedString yes;

	[SerializeField]
	private LocalizedString no;

	[SerializeField]
	private LocalizedString youEarned;

	private Renderer chestRenderer;

	private int currentRarity = -1;

	private SlotController slotController;

	private void Awake()
	{
		chestRenderer = GetComponentInChildren<Renderer>();
		slotController = GetComponentInParent<SlotController>();
		gameObject.SetActive(false);
	}

	public void DrawLotteryToSpawn()
	{
		if (currentRarity != -1)
		{
			return;
		}
		// OFFLINE SHIM: v3.10 gated the draw on
		//   !Advertising.IsRewardedAdReady() && !RemoveAds.IsHaving()
		// but this export ships IsRewardedAdReady() as a hardcoded `return false`
		// (EasyMobile/Advertising.cs:454), and RemoveAds.IsHaving() is false without a
		// PlayFab entitlement. Both were always false, so the gate returned on every
		// single draw and the chest could never spawn. The open path below grants the
		// reward directly when no ad network is available, so the chest is still
		// openable and the gate is no longer needed to keep it honest.
		float value = Random.Range(0f, 1f);
		if (value <= 0.002f)
		{
			currentRarity = 2;
			Spawn(2);
		}
		else if (value <= 0.01f)
		{
			currentRarity = 1;
			Spawn(1);
		}
		else if (value <= 0.03f)
		{
			currentRarity = 0;
			Spawn(0);
		}
	}

	private void Spawn(int rarity)
	{
		gameObject.SetActive(true);
		chestRenderer.material = materials[rarity];
		transform.localPosition = Vector3.up * 5f;
		transform.DOLocalMoveY(0f, 0.5f).SetEase(Ease.OutBounce);
	}

	private void Hide()
	{
		gameObject.SetActive(false);
	}

	public void OnPointerClick(PointerEventData eventData)
	{
		PopupUI.ShowPopup(LocalizationSafe.Get(title), LocalizationSafe.Get(openChestWithRewardedAdMessage), new string[2] { LocalizationSafe.Get(yes), LocalizationSafe.Get(no) }).AddListener(delegate(int x)
		{
			if (RemoveAds.IsHaving())
			{
				DOVirtual.DelayedCall(0.3f, delegate
				{
					RewardAdCompleted(default(RewardedAdNetwork), default(AdPlacement));
				}, true);
			}
			else if (x == 0)
			{
				if (Advertising.IsRewardedAdReady())
				{
					Open();
				}
				else
				{
					// OFFLINE SHIM: Open() shows a rewarded ad and only pays out from the
					// RewardedAdCompleted callback. With the ad client stubbed out that
					// callback never fires, so tapping the chest did nothing at all.
					// Grant the reward directly instead.
					DOVirtual.DelayedCall(0.3f, delegate
					{
						RewardAdCompleted(default(RewardedAdNetwork), default(AdPlacement));
					}, true);
				}
			}
		});
	}

	private void Open()
	{
		if (Advertising.IsRewardedAdReady())
		{
			Advertising.RewardedAdCompleted += RewardAdCompleted;
			Advertising.ShowRewardedAd();
		}
	}

	private void RewardAdCompleted(RewardedAdNetwork network, AdPlacement placement)
	{
		Debug.Log("rewardad_completed");
		int num = Random.Range(currentRarity * 5 + 1, currentRarity * 5 + 6);
		InfiniCoin earn0 = Inventory.BananaValue.Value * num;
		if (Random.Range(0f, 1f) < (float)currentRarity * 0.1f * (float)currentRarity)
		{
			PopupUI.ShowPopup(LocalizationSafe.Get(youEarned), "Jackpot", new string[2] { LocalizationSafe.Get(yes), LocalizationSafe.Get(no) }).AddListener(delegate(int x)
			{
				slotController.StartJackpot();
			});
		}
		else
		{
			float value = Random.Range(0f, 1f);
			string popupTitle = LocalizationSafe.Get(youEarned);
			if (value >= 0.3f)
			{
				PopupUI.ShowPopup(popupTitle, string.Format("{0}Diamonds", earn0), new string[2] { LocalizationSafe.Get(yes), LocalizationSafe.Get(no) }).AddListener(delegate(int x)
				{
					Inventory.Diamond.Earn(earn0);
				});
			}
			else
			{
				PopupUI.ShowPopup(popupTitle, string.Format("{0}G", earn0), new string[2] { LocalizationSafe.Get(yes), LocalizationSafe.Get(no) }).AddListener(delegate(int x)
				{
					Inventory.Gold.Earn(earn0);
				});
			}
		}
		Hide();
		currentRarity = -1;
	}
}
