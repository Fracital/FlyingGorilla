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
