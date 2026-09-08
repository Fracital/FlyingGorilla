using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;

public class LeaderboardRewardPopup : UIView
{
	[Serializable]
	public class RewardData
	{
		public LocalizedString leaderboardName;

		public string title1;

		public string rewardCount1;

		public string title2;

		public string rewardCount2;

		public string title3;

		public string rewardCount3;
	}

	public RewardData[] rewards;

	public TextMeshProUGUI popupTitle;

	public TextMeshProUGUI title1;

	public TextMeshProUGUI count1;

	public TextMeshProUGUI title2;

	public TextMeshProUGUI count2;

	public TextMeshProUGUI title3;

	public TextMeshProUGUI count3;

	public Transform rankUpText;

	public void ShowRewardPopup(int rewardNum)
	{
		if (rewardNum == 1)
		{
			// rewardNum 1 acts as a sentinel for "use the player's own class", so the argument is discarded.
			rewardNum = Mathf.Clamp(Inventory.PlayerRank + 1, 1, rewards.Length - 1);
		}
		RewardData rewardData = rewards[rewardNum];
		title1.text = rewardData.title1;
		count1.text = rewardData.rewardCount1;
		title2.text = rewardData.title2;
		count2.text = rewardData.rewardCount2;
		title3.text = rewardData.title3;
		count3.text = rewardData.rewardCount3;
		rankUpText.gameObject.SetActive(rewardNum < rewards.Length - 1);
		popupTitle.text = LocalizationSafe.Get(rewardData.leaderboardName);
		ShowFromBottom();
	}
}
