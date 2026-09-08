using UnityEngine;
using UnityEngine.Serialization;

// v3.10 behavior: fileName/menuName say "GorillaWingAsset" on the SKIN asset (swapped with GorillaWingScriptableObject); preserved as shipped.
[CreateAssetMenu(fileName = "GorillaWingAsset", menuName = "pinbit/GorillaWingAsset", order = 1)]
public class GorillaSkinAssets : ScriptableObject
{
	private static GorillaSkinAssets _instance;

	public GameObject baseMale;

	[FormerlySerializedAs("gorillaSkins")]
	public GorillaSkinAsset[] gorillaSkinsAsset;

	public static GorillaSkinAssets Instance
	{
		get
		{
			if (_instance == null)
			{
				_instance = Resources.Load<GorillaSkinAssets>("GorillaSkins");
			}
			return _instance;
		}
	}
}
