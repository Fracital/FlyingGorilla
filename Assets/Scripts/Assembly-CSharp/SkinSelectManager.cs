using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class SkinSelectManager : SkinScrollManager
{
	public static SkinSelectManager Instance;

	[HideInInspector]
	public int selectedCharacterId;

	public ObjectScrollView objectScrollController;

	public GorillaSkinSetter questionSprite;

	public GorillaSkinSetter gorillaPrefab;

	public GorillaSkinSetter baseMalePrefab;

	public List<GorillaSkinSetter> gorillaSkinGameObjectList = new List<GorillaSkinSetter>();

	// UI views' OnEnable runs during scene load, before Start, so publish the
	// singleton in Awake or those views dereference a null Instance.
	private void Awake()
	{
		Instance = this;
	}

	private void Start()
	{
		Initialize();
	}

	private void Initialize()
	{
		Instance = this;
		List<GorillaSkinAsset> list = GorillaSkinAssets.Instance.gorillaSkinsAsset.ToList();
		list.Sort((GorillaSkinAsset d1, GorillaSkinAsset d2) => ((int)d2.getWay - (int)d1.getWay) * 100000 + (d1.rarity - d2.rarity) * 100 + (d1.id - d2.id));
		LoadGorillaGameObjects(list);
		selectedCharacterId = GorillaSkinManager.SelectedCharacterId;
		objectScrollController.Initialize();
		int num = list.IndexOf(list.FirstOrDefault((GorillaSkinAsset x) => x.id == selectedCharacterId));
		objectScrollController.Select(num);
		objectScrollController.onSelectedChanged.AddListener(SelectedCharacterIndexChanged);
		SelectedCharacterIndexChanged(num);
	}

	private void OnEnable()
	{
		GorillaSkinManager.onGetNewGorilla.AddListener(ShowNewGorilla);
	}

	private void OnDisable()
	{
		GorillaSkinManager.onGetNewGorilla.RemoveListener(ShowNewGorilla);
	}

	private void LoadGorillaGameObjects(List<GorillaSkinAsset> assetList)
	{
		GorillaSkinDataController instance = GorillaSkinDataController.Instance;
		for (int i = 0; i < assetList.Count; i++)
		{
			GorillaData gorillaData = instance.FindDataById(assetList[i].id);
			GorillaSkinSetter gorillaSkinSetter;
			if (gorillaData.Level <= 0)
			{
				gorillaSkinSetter = Object.Instantiate(questionSprite, base.transform);
				gorillaSkinSetter.data = gorillaData;
			}
			else
			{
				gorillaSkinSetter = InstantiateGorilla(gorillaData);
			}
			gorillaSkinSetter.gameObject.SetActive(false);
			gorillaSkinGameObjectList.Add(gorillaSkinSetter);
		}
		objectScrollController.itemList = gorillaSkinGameObjectList.ConvertAll((GorillaSkinSetter g) => g.gameObject);
	}

	private GorillaSkinSetter InstantiateGorilla(GorillaData data)
	{
		GorillaSkinSetter gorillaSkinSetter = Object.Instantiate(data.IsHuman ? baseMalePrefab : gorillaPrefab, base.transform);
		gorillaSkinSetter.GetComponent<Animator>().applyRootMotion = false;
		gorillaSkinSetter.automaticallyChangeSkin = false;
		gorillaSkinSetter.SetCharacterMaterial(data);
		gorillaSkinSetter.SetWingActive(false);
		return gorillaSkinSetter;
	}

	public void ShowNewGorilla(int id)
	{
		int num = gorillaSkinGameObjectList.FindIndex((GorillaSkinSetter g) => g.data.Id == id);
		List<GameObject> itemList = objectScrollController.itemList;
		GameObject gameObject = itemList[num];
		GorillaSkinSetter gorillaSkinSetter = InstantiateGorilla(gorillaSkinGameObjectList[num].data);
		itemList[num] = gorillaSkinSetter.gameObject;
		gorillaSkinGameObjectList[num] = gorillaSkinSetter;
		Object.Destroy(gameObject);
		objectScrollController.AlignmentAllItems();
		objectScrollController.SetPositionX(itemList[num].transform.localPosition.x);
		objectScrollController.Select(num);
	}

	private void SelectedCharacterIndexChanged(int index)
	{
		GorillaData data = gorillaSkinGameObjectList[index].data;
		selectedCharacterId = data.Id;
		ShowRarityEffect(data.Rarity);
		GorillaSkinSelectView.Instance.SetGorillaSkinSelectUi(data);
	}
}
