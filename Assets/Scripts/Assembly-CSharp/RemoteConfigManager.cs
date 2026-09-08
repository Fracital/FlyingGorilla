using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Firebase.Extensions;
using Firebase.RemoteConfig;
using Unity.RemoteConfig;
using UnityEngine;

public class RemoteConfigManager : MonoBehaviour
{
	[SerializeField]
	private TextAsset slotSymbolSettingJson;

	private static bool _isInitialized;

	private void Start()
	{
		if (!_isInitialized)
		{
			InitializeUnityRemoteConfig();
			InitializeFirebaseRemoteConfig();
			_isInitialized = true;
		}
	}

	private void InitializeFirebaseRemoteConfig()
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		// PLATFORM SHIM: Firebase ships no WebGL native library, so touching
		// FirebaseRemoteConfig.DefaultInstance runs a static initializer that throws
		// DllNotFoundException('FirebaseCppApp-8_10_1') -> TypeInitializationException
		// and makes the player upload a crash report during boot. OfflineBackend
		// already mirrors every default registered below, so skipping this leaves the
		// same effective values.
		OfflineBackend.Warn("RemoteConfig", "Firebase native libraries are not available on WebGL");
		return;
#else
		Dictionary<string, object> defaults = new Dictionary<string, object>();
		defaults.Add("SlotSymbolSettings", slotSymbolSettingJson.text);
		defaults.Add("GameMachineType", 1);
		defaults.Add("Survey", true);
		defaults.Add("AdFrequency", 2.5);
		defaults.Add("AdScoreDivide", 100);
		defaults.Add("LevelModeSpeed0", 25);
		defaults.Add("LevelModeSpeed10", 30);
		defaults.Add("LevelModeSpeed20", 25);
		defaults.Add("LevelModeSpeed30", 30);
		defaults.Add("LevelModeSpeed40", 40);
		defaults.Add("LevelModeSpeed50", 60);
		defaults.Add("EndlessModeStartSpeed", 25);
		defaults.Add("EndlessModeStartSpeedUp", 0.8);
		// DELIBERATE DEVIATION FROM v3.10 -- this key is NOT registered in the binary.
		// PlayerController.ApplyRemoteConfig reads "EndlessModeSpeedUp", but the binary's
		// default set only contains "EndlessModeStartSpeedUp" (both literals verified as
		// distinct entries in the IL2CPP metadata). In production the live Firebase fetch
		// supplied "EndlessModeSpeedUp" from the server, so the mismatch stayed latent.
		// Without a real Firebase project the fetch fails (http 400), the key is unset, and
		// ConfigValue.DoubleValue throws FormatException -- which aborts PlayerController.Start()
		// before the player is positioned, breaking gorilla spawn and leaving invincibleManager
		// null (NullReferenceException in OnDisable). Registering the same 0.8 default makes the
		// boot path survive offline while leaving the v3.10 read site at PlayerController.cs:96
		// completely untouched. Remove this line once real Firebase credentials are wired up.
		defaults.Add("EndlessModeSpeedUp", 0.8);
		defaults.Add("EndlessModeObstacleInterval", 14);
		defaults.Add("LevelModeObstacleInterval", 14);
		defaults.Add("SlotPayoutMultiplierBase", 0.95);
		FirebaseRemoteConfig.DefaultInstance.SetDefaultsAsync(defaults).ContinueWithOnMainThread(delegate
		{
			FetchDataAsync();
		});
#endif
	}

	private void InitializeUnityRemoteConfig()
	{
		ConfigManager.FetchCompleted += ApplyRemoteSettings;
		ConfigManager.FetchConfigs(default(LotteryManager.userAttributes), new LotteryManager.appAttributes
		{
			clearedLevel = GamePlayManager.GetClearedLevel(),
			bestScore = Score.BestScore
		});
	}

	public Task FetchDataAsync()
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		// PLATFORM SHIM: see InitializeFirebaseRemoteConfig.
		return Task.CompletedTask;
#else
		Debug.Log("Fetching data...");
		return FirebaseRemoteConfig.DefaultInstance.FetchAsync(TimeSpan.Zero).ContinueWithOnMainThread(delegate
		{
			FirebaseRemoteConfig.DefaultInstance.ActivateAsync();
		});
#endif
	}

	private void ApplyRemoteSettings(ConfigResponse configResponse)
	{
	}
}
