using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GatchaManager
{
	private float gorillaSkinRate = 0.5f;

	public List<GatchaResultData> Draw(int count)
	{
		List<GatchaResultData> list = new List<GatchaResultData>();
		for (int i = 0; i < count; i++)
		{
			list.Add((Random.Range(0f, 1f) >= gorillaSkinRate) ? DrawWing() : DrawGorilla());
		}
		return list;
	}

	private GatchaResultData DrawWing()
	{
		// Roll starts at 1, so wing 0 is never drawn.
		int id = Random.Range(1, GorillaWing.Instance.gorillaWingAsset.wingAssets.Length);
		bool isHaving = GorillaWing.IsHavingWings[id];
		GorillaWing.Instance.GetNew(id);
		return new GatchaResultData(!isHaving, GatchaItemType.Wing, id);
	}

	private GatchaResultData DrawGorilla()
	{
		List<GorillaSkinAsset> list = GorillaSkinAssets.Instance.gorillaSkinsAsset.Where((GorillaSkinAsset a) => a.getWay == GorillaGetWay.Random).ToList();
		GorillaSkinAsset gorillaSkinAsset = list[Random.Range(0, list.Count)];
		bool isHaving = GorillaSkinManager.CheckHaving(gorillaSkinAsset.id);
		GorillaSkinManager.GetNewCharacter(gorillaSkinAsset.id);
		if (!isHaving)
		{
			GorillaSkinManager.onGetNewGorilla.Invoke(gorillaSkinAsset.id);
			AchievementManager.Instance.SendSkin();
		}
		return new GatchaResultData(!isHaving, GatchaItemType.Skin, gorillaSkinAsset.id);
	}
}
