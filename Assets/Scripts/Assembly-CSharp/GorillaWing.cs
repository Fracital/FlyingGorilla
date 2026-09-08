using UnityEngine;

public class GorillaWing : MonoBehaviour
{
	public static GorillaWing Instance;

	public GorillaWingScriptableObject gorillaWingAsset;

	public GameObject wing;

	public bool automaticallyChangeWingMaterial = true;

	private Renderer _wingRenderer;

	private static int _currentWing = -1;

	public static bool[] IsHavingWings;

	public static IntUnityEvent OnGetNewWing = new IntUnityEvent();

	private void OnEnable()
	{
		if (_currentWing == -1)
		{
			_currentWing = PlayerPrefs.GetInt("CurrentWing", 0);
			LoadHavingData();
		}
		if (Instance == null)
		{
			Instance = this;
		}
		if (!_wingRenderer)
		{
			wing = base.transform.GetChild(0).gameObject;
			_wingRenderer = wing.GetComponent<Renderer>();
		}
		if (automaticallyChangeWingMaterial)
		{
			ChangeWing(_currentWing);
		}
	}

	private void LoadHavingData()
	{
		string @string = PlayerPrefs.GetString("WingHavingData", "1");
		IsHavingWings = new bool[gorillaWingAsset.wingAssets.Length];
		for (int i = 0; i < gorillaWingAsset.wingAssets.Length; i++)
		{
			IsHavingWings[i] = i < @string.Length && @string[i] == '1';
		}
	}

	private void SaveHavingData()
	{
		string text = "";
		for (int i = 0; i < IsHavingWings.Length; i++)
		{
			text += (IsHavingWings[i] ? 1 : 0).ToString();
		}
		PlayerPrefs.SetString("WingHavingData", text);
	}

	public static int GetCurrentWingId()
	{
		return _currentWing;
	}

	public void HideWing()
	{
		// v3.10 bug: disables the whole GorillaWing object rather than the `wing` child.
		base.gameObject.SetActive(false);
	}

	public void ChangeWing(int wingNum)
	{
		ChangeUsingWing(wingNum);
		wing.SetActive(wingNum != 0);
		ChangeWingMaterial(wingNum);
	}

	public void ChangeWingMaterial(int wingNum)
	{
		_wingRenderer.material = gorillaWingAsset.wingAssets[wingNum].material;
	}

	public static void ChangeUsingWing(int wingNum)
	{
		_currentWing = wingNum;
		PlayerPrefs.SetInt("CurrentWing", _currentWing);
	}

	public void GetNew(int wingId)
	{
		if (!IsHavingWings[wingId])
		{
			OnGetNewWing.Invoke(wingId);
		}
		IsHavingWings[wingId] = true;
		// v3.10 quirk: saves through the static Instance instead of this.
		Instance.SaveHavingData();
	}
}
