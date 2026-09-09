using System.Collections.Generic;
using GR_InfiniCoin;
using UnityEngine;

public static class GorillaSkinManager
{
	private static bool _isInitialized;

	private const string GorillaSkinAssetPath = "GorillaSkins";

	private static GorillaSkinAssets _gorillaSkinAssets;

	public static readonly float GachaCostPower = 1.3f;

	public static IntUnityEvent onGetNewGorilla = new IntUnityEvent();

	private static int _gatchaCount;

	private static List<int> _notHavingAchievementGorillaSkinIds = new List<int>();

	private static GorillaSkinDataController _skinSaveData;

	public static int SelectedCharacterId { get; private set; }

	public static GorillaData SelectedCharacterData => FindDataById(SelectedCharacterId);

	public static int HavingCharacterCount => _skinSaveData.HavingSkinCount;

	// .cctor tail-calls Initialize at 0x134BAFC, so first static access self-initializes.
	static GorillaSkinManager()
	{
		Initialize();
	}

	public static void Initialize()
	{
		if (!_isInitialized)
		{
			SelectedCharacterId = PlayerPrefs.GetInt("UsingCharacterId", 0);
			_gorillaSkinAssets = GorillaSkinAssets.Instance;
			_skinSaveData = GorillaSkinDataController.Instance;
			_isInitialized = true;
			_gatchaCount = PlayerPrefs.GetInt("GatchaCount", 0);
		}
	}

	public static GorillaData FindDataById(int id)
	{
		Initialize();
		return _skinSaveData.FindDataById(id);
	}

	public static void ChangeSelectedCharacter(int id)
	{
		SelectedCharacterId = id;
		PlayerPrefs.SetInt("UsingCharacterId", SelectedCharacterId);
		SetBuffs();
	}

	public static bool CheckHaving(int id)
	{
		return FindDataById(id).Level > 0;
	}

	public static void GetNewCharacter(int id)
	{
		_skinSaveData.GetNewSkin(id);
	}

	public static int GetLevel(int id)
	{
		return FindDataById(id).Level;
	}

	public static InfiniCoin GetGatchaCost()
	{
		return Currency.Pow(GachaCostPower, HavingCharacterCount);
	}

	public static string GetAbilityName(int id)
	{
		return GetAbility(id).Name;
	}

	public static float GetAbilityPercent(int id)
	{
		GorillaData gorillaData = FindDataById(id);
		return gorillaData.Ability.power * (float)gorillaData.Level;
	}

	public static int GetRarity(int id)
	{
		return FindDataById(id).Rarity;
	}

	public static GorillaAbility.Types CurrentAbilityType()
	{
		return GetAbility(SelectedCharacterId).type;
	}

	public static GorillaAbility GetAbility(int id)
	{
		return FindDataById(id).Ability;
	}

	// Consumers add 1 to this, so 0 is the identity. A matching ability returns ~1.0 instead, roughly doubling the effect.
	public static float GetAbilityRate(GorillaAbility.Types type)
	{
		if (CurrentAbilityType() == type)
		{
			return (GetAbilityPercent(SelectedCharacterId) + 100f) * 0.01f;
		}
		return 0f;
	}

	public static void SetBuffs()
	{
		InvincibleManager.InvincibleBuffRate = GetAbilityRate(GorillaAbility.Types.InvincibleTime);
		Banana.MoneyBoostRate = GetAbilityRate(GorillaAbility.Types.CoinValue);
		Score.BoostRate = GetAbilityRate(GorillaAbility.Types.ScoreBoost);
	}
}
