using System.Collections.Generic;
using GR_InfiniCoin;
using Pinbit.SlotMachine;
using UnityEngine;

public class LotteryPrizeView : MonoBehaviour
{
	public LotteryManager lotteryManager;

	public static LotteryPrizeView Instance;

	public PayoutCell[] payoutCells;

	public Renderer[] ballRenderers;

	[SerializeField]
	private Texture diamondTexture;

	[SerializeField]
	private Texture goldTexture;

	[SerializeField]
	private Texture bananaTexture;

	private void Awake()
	{
		Instance = this;
	}

	private void Start()
	{
		Initialize();
	}

	private void Initialize()
	{
		SlotController slotController = lotteryManager.currentMachine.GetComponent<SlotController>();
		List<SlotSymbol> symbols = slotController.symbols;
		int cell = 0;
		int materialIndex = 2;
		for (int i = 1; i <= 4; i++)
		{
			if (cell >= payoutCells.Length)
			{
				return;
			}
			SlotSymbol symbol = symbols[i];
			Sprite symbolSprite = symbol.prefab.transform.GetChild(0).GetComponent<SpriteRenderer>().sprite;
			Texture payoutTexture = ((symbol.payoutType == LotteryPayoutType.Diamond) ? diamondTexture : ((symbol.payoutType == LotteryPayoutType.Gold) ? goldTexture : bananaTexture));
			for (int lineCount = 3; lineCount >= 2; lineCount--)
			{
				float payoutValue = ((lineCount == 3) ? symbol.win3PayoutValue : symbol.win2PayoutValue);
				if (payoutValue != 0f)
				{
					InfiniCoin payout = slotController.TryCost() * payoutValue;
					Material[] ballMaterials = ((LotteryWheel)lotteryManager.currentMachine).ballMaterials;
					payoutCells[cell].SetCell(symbolSprite, lineCount, payoutTexture, payout.ToString());
					ballRenderers[cell].material = ballMaterials[materialIndex];
					cell++;
				}
				materialIndex++;
			}
		}
	}

	public void ResetRuleText()
	{
		// v3.10: the loop body is empty, so this walks payoutCells without changing anything
		for (int i = 0; i < payoutCells.Length; i++)
		{
		}
	}
}
