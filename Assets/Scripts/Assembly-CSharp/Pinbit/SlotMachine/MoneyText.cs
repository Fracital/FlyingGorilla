using GR_InfiniCoin;
using TMPro;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class MoneyText : MonoBehaviour
	{
		public TextMeshPro text;

		private SlotController slotController;

		public void Initialize(SlotController controller)
		{
			slotController = controller;
			if (text)
			{
				slotController.effectController.onSpinStart.AddListener(UpdateText);
			}
		}

		private void UpdateText()
		{
			text.text = string.Format("{0}", Inventory.Gold.Value / slotController.TryCost());
		}

		public bool PayMoney()
		{
			InfiniCoin cost = slotController.TryCost();
			if (Inventory.Gold.Value <= cost)
			{
				return false;
			}
			Inventory.Gold.Consume(cost);
			return true;
		}
	}
}
