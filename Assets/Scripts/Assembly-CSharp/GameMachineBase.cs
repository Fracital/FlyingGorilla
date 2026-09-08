using GR_InfiniCoin;
using UnityEngine;

public abstract class GameMachineBase : MonoBehaviour
{
	public int machineGrade;

	[HideInInspector]
	public int state;

	public abstract void SetGrade(int lv);

	public abstract InfiniCoin GetLevelUpEfficiencyCost();

	public abstract InfiniCoin TryCost(int bet);

	public abstract void Play();
}
