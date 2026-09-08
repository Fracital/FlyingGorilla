using System;
using UnityEngine.Localization;

[Serializable]
public class GorillaAbility
{
	public enum Types
	{
		ScoreBoost = 0,
		Speed = 1,
		InvincibleTime = 2,
		CoinValue = 3,
		DiamondSpawn = 4
	}

	public Types type;

	public float power = 1f;

	public string Name => LocalizationSafe.Get(new LocalizedString("Ability", type.ToString()));
}
