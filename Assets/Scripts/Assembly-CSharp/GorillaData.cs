using UnityEngine;

public class GorillaData
{
	public int Id;

	public int Rarity;

	public int Level { get; private set; }

	public int Candy { get; private set; }

	public GorillaAbility Ability { get; private set; }

	public GorillaSkinAsset SkinAsset;

	public bool IsHuman;

	private readonly IGorillaGetter gorillaGetter;

	private string LevelSaveKey => string.Format("Gorilla{0}Level", Id);

	private string CandySaveKey => string.Format("GorillaCandy{0}Level", Id);

	// The id parameter is ignored; the key is always built from this.Id.
	private string ExperienceSaveKey(int id)
	{
		return string.Format("Gorilla{0}Experience", Id);
	}

	public GorillaData(GorillaSkinAsset skinAsset)
	{
		SkinAsset = skinAsset;
		Id = skinAsset.id;
		Rarity = skinAsset.rarity;
		LoadSaveData();
		Ability = skinAsset.ability;
		IsHuman = skinAsset.isHuman;
		switch (skinAsset.getWay)
		{
		case GorillaGetWay.RewardedAd:
			gorillaGetter = new RewardedAdGetter();
			break;
		case GorillaGetWay.Level:
			gorillaGetter = new LevelGetter(skinAsset.requireValue);
			break;
		case GorillaGetWay.Score:
			gorillaGetter = new ScoreGetter(skinAsset.requireValue);
			break;
		case GorillaGetWay.Default:
			gorillaGetter = new DefaultGetter();
			break;
		default:
			gorillaGetter = new RandomGetter();
			break;
		}
	}

	public bool IsHaving()
	{
		return Level > 0;
	}

	private void Save()
	{
		PlayerPrefs.SetInt(LevelSaveKey, Level);
		PlayerPrefs.SetInt(CandySaveKey, Candy);
	}

	private void LoadSaveData()
	{
		int experience = PlayerPrefs.GetInt(ExperienceSaveKey(Id));
		Level = Mathf.Clamp(PlayerPrefs.GetInt(LevelSaveKey, OldExperienceToOldLevel(experience)), 0, 100);
		if (SkinAsset.getWay == GorillaGetWay.Default && Level <= 0)
		{
			GetGorilla();
		}
		Candy = PlayerPrefs.GetInt(CandySaveKey);
		Debug.Log(string.Format("Save Data {0} is Loaded", Id));
	}

	public string GetWayText()
	{
		return gorillaGetter.GetWayText();
	}

	public GorillaGetWay GetWay()
	{
		return gorillaGetter.GetWay();
	}

	private int OldExperienceToOldLevel(int experience)
	{
		return Mathf.CeilToInt(Mathf.Pow(experience, 0.33333f));
	}

	// v3.10: when Level != 0 the candy path saves twice - EarnCandy already calls Save().
	public void GetGorilla()
	{
		if (Level != 0)
		{
			EarnCandy(2);
		}
		else
		{
			Level = 1;
		}
		Save();
	}

	public float GetAbilityPercent()
	{
		return Ability.power * (float)Level;
	}

	public bool CheckMeetRequirementToGet()
	{
		return gorillaGetter.CheckMeetRequirementToGet();
	}

	public int LevelUpCandyCost()
	{
		return Level * Level;
	}

	public bool TryLevelUp(bool isPayCost, bool isRewardedAdWatched)
	{
		float num = 50f / (float)Level + 50f;
		if (isRewardedAdWatched)
		{
			num = Mathf.Clamp(num + 25f, 0f, 100f);
		}
		bool flag = Random.Range(0f, 100f) <= num;
		if (isPayCost)
		{
			Candy -= LevelUpCandyCost();
		}
		Level = Mathf.Clamp(Level + (flag ? 1 : -1), 1, 100);
		Save();
		return flag;
	}

	public void EarnCandy(int value)
	{
		Candy += value;
		Save();
	}

	public void SetAuthoritative(int level, int candy)
	{
		Level = Mathf.Clamp(level, 0, 100);
		Candy = Mathf.Max(0, candy);
		Save();
	}

	public float LevelUpPercent(bool isRewarded)
	{
		float num = 50f / (float)Level + 50f;
		if (isRewarded)
		{
			return Mathf.Clamp(num + 25f, 0f, 100f);
		}
		return num;
	}
}
