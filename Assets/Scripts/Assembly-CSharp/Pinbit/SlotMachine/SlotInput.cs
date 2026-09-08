using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class SlotInput : MonoBehaviour
	{
		private SlotController slotController;

		private void Start()
		{
			slotController = GetComponent<SlotController>();
		}

		private void Update()
		{
			if (Input.GetButtonDown("Fire1"))
			{
				slotController.DoNext();
			}
		}
	}
}
