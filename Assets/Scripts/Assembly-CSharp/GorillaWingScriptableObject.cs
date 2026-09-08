using UnityEngine;

// v3.10 behavior: fileName says "GorillaSkinAsset" on the WING asset (swapped with GorillaSkinAssets); preserved as shipped.
[CreateAssetMenu(fileName = "GorillaSkinAsset", menuName = "pinbit/GorillaWings", order = 1)]
public class GorillaWingScriptableObject : ScriptableObject
{
	public WingAsset[] wingAssets;
}
