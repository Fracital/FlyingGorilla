using UnityEngine;

public class WingSelectManager : SkinScrollManager
{
	public static WingSelectManager Instance;

	[Header("------")]
	public GameObject wingPrefab;

	public GorillaWingScriptableObject wingAsset;

	public GameObject notHavingPrefab;

	public ObjectScrollView wingScroll;

	private void Awake()
	{
		Instance = this;
		LoadWings();
		wingScroll.Initialize();
		GorillaWing.OnGetNewWing.AddListener(ShowNewWing);
		wingScroll.onSelectedChanged.AddListener(delegate(int select)
		{
			ShowRarityEffect(0);
			if (GorillaWing.IsHavingWings[select])
			{
				RankedApi.Instance.SelectSkin("wing", select, failure =>
				{
					if (failure != null) PopupUI.ShowToast(failure);
				});
			}
			GorillaSkinSelectView.Instance.SetGorillaSkinSelectUiToWing();
		});
	}

	private void LoadWings()
	{
		for (int i = 0; i < wingAsset.wingAssets.Length; i++)
		{
			GameObject gameObject = (GorillaWing.IsHavingWings[i] ? InstantiateWing(i) : Object.Instantiate(notHavingPrefab, base.transform));
			gameObject.SetActive(false);
			wingScroll.itemList.Add(gameObject);
		}
	}

	public GameObject InstantiateWing(int id)
	{
		GameObject gameObject = Object.Instantiate(wingPrefab, base.transform);
		Renderer componentInChildren = gameObject.GetComponentInChildren<Renderer>();
		componentInChildren.material = wingAsset.wingAssets[id].material;
		if (id == 0)
		{
			componentInChildren.enabled = false;
		}
		return gameObject;
	}

	private void OnEnable()
	{
		wingScroll.Select(GorillaWing.GetCurrentWingId());
	}

	private void OnDestroy()
	{
		GorillaWing.OnGetNewWing.RemoveListener(ShowNewWing);
	}

	public void ShowNewWing(int id)
	{
		Debug.Log(string.Format("Show New Wing of {0}", id));
		GameObject gameObject = wingScroll.itemList[id];
		wingScroll.itemList[id] = InstantiateWing(id);
		Object.Destroy(gameObject);
		wingScroll.AlignmentAllItems();
		wingScroll.Select(id);
	}
}
