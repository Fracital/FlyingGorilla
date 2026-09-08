using UnityEngine;
using UnityEngine.Events;

namespace Pinbit.SlotMachine
{
	public class EffectController : MonoBehaviour
	{
		public GameObject[] receivers;

		public UnityEvent onSpinStart;

		public UnityEvent onWinNotice;

		public UnityEvent onReach;

		public UnityEvent onSpinEnd;

		public UnityEvent onWin;

		public UnityEvent onBigWin;

		public UnityEvent onJackpot;

		public UnityEventInt chanceRemainingChanged;

		private void Start()
		{
			// v3.10: onJackpot, chanceRemainingChanged and IEffectReceiver.Lose are never wired up here.
			for (int i = 0; i < receivers.Length; i++)
			{
				IEffectReceiver effectReceiver = receivers[i].GetComponent<IEffectReceiver>();
				onSpinStart.AddListener(effectReceiver.SpinStart);
				onWinNotice.AddListener(effectReceiver.WinNotice);
				onReach.AddListener(effectReceiver.Reach);
				onSpinEnd.AddListener(effectReceiver.SpinEnd);
				onWin.AddListener(effectReceiver.Win);
				onBigWin.AddListener(effectReceiver.BigWin);
			}
		}
	}
}
