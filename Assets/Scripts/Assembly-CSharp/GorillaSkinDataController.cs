using System.Collections.Generic;
using UnityEngine;

public class GorillaSkinDataController
{
	private static GorillaSkinDataController _instance;

	private List<GorillaData> gorillaDataList;

	public int HavingSkinCount;

	public static GorillaSkinDataController Instance => _instance ?? (_instance = new GorillaSkinDataController());

	private GorillaSkinDataController()
	{
		LoadSaveData(Resources.Load<GorillaSkinAssets>("GorillaSkins"));
	}

	public GorillaData FindDataById(int id)
	{
		return gorillaDataList.Find((GorillaData d) => d.Id == id);
	}

	public void GetNewSkin(int id)
	{
		GorillaData gorillaData = FindDataById(id);
		if (gorillaData.Level <= 0)
		{
			HavingSkinCount++;
		}
		gorillaData.GetGorilla();
	}

	public void ApplyAuthoritative(RankedApi.SkinItem[] items)
	{
		var previouslyOwned = new HashSet<int>();
		foreach (GorillaData data in gorillaDataList)
			if (data.Level > 0) previouslyOwned.Add(data.Id);
		HavingSkinCount = 0;
		foreach (GorillaData data in gorillaDataList) data.SetAuthoritative(0, 0);
		if (items != null)
		{
			foreach (RankedApi.SkinItem item in items)
			{
				if (item == null || item.kind != "gorilla") continue;
				GorillaData data = FindDataById(item.item_id);
				if (data == null) continue;
				data.SetAuthoritative(item.level, item.candy);
				if (item.level > 0 && !previouslyOwned.Contains(item.item_id)) GorillaSkinManager.onGetNewGorilla.Invoke(item.item_id);
			}
		}
		foreach (GorillaData data in gorillaDataList)
			if (data.Level > 0) HavingSkinCount++;
	}

	private void LoadSaveData(GorillaSkinAssets skinAssets)
	{
		gorillaDataList = new List<GorillaData>();
		for (int i = 0; i < skinAssets.gorillaSkinsAsset.Length; i++)
		{
			GorillaData gorillaData = new GorillaData(skinAssets.gorillaSkinsAsset[i]);
			gorillaDataList.Add(gorillaData);
			if (gorillaData.Level > 0)
			{
				HavingSkinCount++;
			}
		}
	}
}
