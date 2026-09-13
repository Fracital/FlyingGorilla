using GR_InfiniCoin;
using Pinbit.SlotMachine;
using UnityEngine;

public class SlotPayout : MonoBehaviour
{
	private SlotController slotController;

	public ResultPanel resultPanel;

	public Texture gold;

	public Texture diamond;

	public Texture banana;

	private void Start()
	{
		slotController = GetComponent<SlotController>();
	}

	private void GetGold(InfiniCoin amount)
	{
		resultPanel.ShowResult(gold, string.Format("{0}", amount));
	}

	private void GetDiamond(InfiniCoin amount)
	{
		resultPanel.ShowResult(diamond, string.Format("{0}", amount));
	}

	private void GetBananaValue(InfiniCoin amount)
	{
		resultPanel.ShowResult(banana, string.Format("{0}", amount));
	}

	public void ShowServerPayout(string payoutType, InfiniCoin amount)
	{
		switch (payoutType)
		{
		case "diamond":
			GetDiamond(amount);
			break;
		case "gold":
			GetGold(amount);
			break;
		case "banana":
			GetBananaValue(amount);
			break;
		}
	}

	public void Win3(SlotSymbol symbol, InfiniCoin multiplier)
	{
		switch (symbol.payoutType)
		{
		case LotteryPayoutType.Diamond:
			GetDiamond(multiplier * symbol.win3PayoutValue);
			break;
		case LotteryPayoutType.Gold:
			GetGold(multiplier * symbol.win3PayoutValue);
			break;
		case LotteryPayoutType.BananaValue:
			GetBananaValue(multiplier * symbol.win3PayoutValue);
			break;
		}
	}

	public void Win2(SlotSymbol symbol, InfiniCoin multiplier)
	{
		// v3.10 bug: Win2 pays win3PayoutValue instead of win2PayoutValue
		switch (symbol.payoutType)
		{
		case LotteryPayoutType.Diamond:
			GetDiamond(multiplier * symbol.win3PayoutValue);
			break;
		case LotteryPayoutType.Gold:
			GetGold(multiplier * symbol.win3PayoutValue);
			break;
		case LotteryPayoutType.BananaValue:
			GetBananaValue(multiplier * symbol.win3PayoutValue);
			break;
		}
	}
}
