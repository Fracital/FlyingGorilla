using UnityEngine;

public class LotteryMachineTypeSetting : MonoBehaviour
{
	public void SetType(string type)
	{
		PlayerPrefs.SetInt("LotteryMachineTypeDebug", int.Parse(type));
	}
}
