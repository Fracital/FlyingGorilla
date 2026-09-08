using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class SlotExp : MonoBehaviour
	{
		private float exp;

		private int lv;

		public UnityEventFloat onEarnExp;

		public UnityEventInt onLevelUp;

		public LevelPanel levelPanel;

		private void Awake()
		{
			lv = PlayerPrefs.GetInt("SlotLv_", 1);
			exp = PlayerPrefs.GetFloat("SlotExp_", 0f);
			levelPanel.UpdateExpFill(exp);
			levelPanel.UpdateLvText(lv, false);
		}

		public void EarnExp(float val = 1f)
		{
			// v3.10 bug: the Pow term is dead above lv 1, so the requirement jumps 105 -> flat 300.
			float need = ((lv <= 1) ? (Mathf.Pow(2f, lv) * 2.5f + 100f) : 300f);
			exp += val / need;
			onEarnExp.Invoke(exp);
			if (exp >= 1f)
			{
				LevelUp();
			}
			Save();
		}

		private void LevelUp()
		{
			lv++;
			exp -= 1f;
			onLevelUp.Invoke(lv);
			AnalyticsEvent.LevelUp("SlotMachine", lv);
			PlayFabSendScore.PostSlotMachineLevel(lv);
		}

		private void Save()
		{
			PlayerPrefs.SetInt("SlotLv_", lv);
			PlayerPrefs.SetFloat("SlotExp_", exp);
		}
	}
}
