using System;
using UnityEngine;
using UnityEngine.Localization;

[Serializable]
public class LotteryPrize
{
	public string Name;

	public LocalizedString popUpTitle;

	public LocalizedString message;

	public float Percent;

	public PrizeType PrizeType;

	public float Amount;

	public AudioClip[] GetSound;

	public Material ballMaterial;

	public void GetPrize()
	{
		float multip = getMultip();
		switch (PrizeType)
		{
		case PrizeType.GP:
			Inventory.Gold.Earn(multip * Amount);
			break;
		case PrizeType.JPPercentMultipleUp:
			LotteryWheel.Instance.jpUpPercent += Amount * Mathf.Pow(LotteryWheel.Instance.PrizeRateOfGrade / (float)LotteryWheel.Instance.CostRateOfGrade, LotteryWheel.Instance.machineGrade);
			LotteryPrizeView.Instance.ResetRuleText();
			break;
		case PrizeType.SkinEgg:
			Inventory.Diamond.Earn(multip * Amount);
			TitleCameraScript.Shake();
			break;
		case PrizeType.NewMachine:
			if (Inventory.LotteryMachineLevelMax == LotteryWheel.Instance.machineGrade)
			{
				Inventory.LotteryMachineLevelMaxUpToX(Inventory.LotteryMachineLevelMax + 1);
				LotteryWheel.Instance.body.handleVelocity = 0f;
				LotteryWheel.Instance.jpUpPercent = 0f;
				LotteryView.Instance.ResetUI();
				TitleCameraScript.Shake();
			}
			break;
		case PrizeType.CoinValue:
		{
			// Commit to the server so the multiplier survives the next wallet sync.
			GR_InfiniCoin.InfiniCoin gain = multip * Amount;
			RankedApi.Instance.ClaimBananaValue(gain, null);
			break;
		}
		}
	}

	public string GetHistoryText()
	{
		float multip = getMultip();
		switch (PrizeType)
		{
		case PrizeType.Blank:
			return "blank";
		case PrizeType.GP:
			return "+" + Currency.MakeReadable(multip * Amount) + "G";
		case PrizeType.JPPercentMultipleUp:
			return string.Format("??? {0:F2}%UP", Amount * Mathf.Pow(LotteryWheel.Instance.PrizeRateOfGrade / (float)LotteryWheel.Instance.CostRateOfGrade, LotteryWheel.Instance.machineGrade));
		case PrizeType.SkinEgg:
			return "<sprite=\"egg0\" index=0>x" + Currency.MakeReadable(multip * Amount);
		case PrizeType.NewMachine:
			return string.Format("???(+{0:F2}%)", LotteryWheel.Instance.jpUpPercent);
		case PrizeType.CoinValue:
			return "+" + Currency.MakeReadable(multip * Amount) + "G/<sprite=\"GP3D\" index=0>";
		default:
			return string.Empty;
		}
	}

	private float getMultip()
	{
		return Mathf.Pow(LotteryWheel.Instance.PrizeRateOfGrade, LotteryWheel.Instance.machineGrade);
	}

	public string GetRuleExplanation()
	{
		float multip = getMultip();
		switch (PrizeType)
		{
		case PrizeType.Blank:
			return "blank";
		case PrizeType.GP:
		case PrizeType.SkinEgg:
		case PrizeType.CoinValue:
			return "x" + Currency.MakeReadable(multip * Amount);
		case PrizeType.JPPercentMultipleUp:
			return string.Format("{0:F2}%UP", Amount * Mathf.Pow(LotteryWheel.Instance.PrizeRateOfGrade / (float)LotteryWheel.Instance.CostRateOfGrade, LotteryWheel.Instance.machineGrade));
		case PrizeType.NewMachine:
			return string.Format("{0}", LotteryWheel.Instance.machineGrade + 1);
		default:
			return string.Empty;
		}
	}
}
