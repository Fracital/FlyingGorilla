using Firebase.Analytics;
using GR_InfiniCoin;
using UnityEngine;

public class FirebaseAnalyticsManager : MonoBehaviour
{
	public static FirebaseAnalyticsManager Instance;

	private const string EventEndlessModeStart = "EndlessModeStart";

	private const string EventEndlessModeEnd = "EndlessModeEnd";

	private void Awake()
	{
		Instance = this;
	}

	private void Start()
	{
	}

	// OFFLINE SHIM: no v3.10 counterpart. FirebaseAnalytics.LogEvent throws when no valid
	// OFFLINE SHIM: FirebaseApp exists. Every LogEvent below is fire-and-forget telemetry
	// OFFLINE SHIM: called from gameplay transitions, so a throw would abort run start/end.
	private static void SafeLog(string scope, System.Action logCall)
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		// PLATFORM SHIM: see OfflineBackend.TryGet. Invoking the delegate would touch
		// Firebase.Analytics types and raise TypeInitializationException per event.
		OfflineBackend.Warn("Analytics", "Firebase native libraries are not available on WebGL");
#else
		OfflineBackend.Try("Analytics:" + scope, logCall);
#endif
	}

	public void SetUserProperty()
	{
	}

	public void SendEndlessModeScore(int score)
	{
		// OFFLINE SHIM: Parameter[] construction touches Firebase types whose static
		// OFFLINE SHIM: initializer throws DllNotFoundException when the native lib is
		// OFFLINE SHIM: missing. It must be built INSIDE the delegate so OfflineBackend.Try
		// OFFLINE SHIM: catches it. Outside, the throw escaped the caller (StageClear).
		SafeLog("PostScore", delegate
		{
			Parameter[] parameters = new Parameter[1]
			{
				new Parameter(FirebaseAnalytics.ParameterScore, score)
			};
			FirebaseAnalytics.LogEvent(FirebaseAnalytics.EventPostScore, parameters);
		});
	}

	public void EndlessModeStart()
	{
		SafeLog("EndlessModeStart", delegate
		{
			FirebaseAnalytics.LogEvent("EndlessModeStart");
		});
	}

	public void LevelModeStart(int stageLevel)
	{
		SafeLog("LevelStart", delegate
		{
			FirebaseAnalytics.LogEvent(FirebaseAnalytics.EventLevelStart, FirebaseAnalytics.ParameterLevelName, stageLevel);
		});
	}

	public void LevelModeEnd(int stageLevel, float progress)
	{
		// OFFLINE SHIM: Parameter[] construction touches Firebase types whose static
		// OFFLINE SHIM: initializer throws DllNotFoundException when the native lib is
		// OFFLINE SHIM: missing. It must be built INSIDE the delegate so OfflineBackend.Try
		// OFFLINE SHIM: catches it. Outside, the throw escaped the caller (StageClear).
		SafeLog("LevelEnd", delegate
		{
			Parameter[] parameters = new Parameter[3]
			{
				new Parameter(FirebaseAnalytics.ParameterLevelName, stageLevel),
				new Parameter("progressRate", progress),
				new Parameter(FirebaseAnalytics.ParameterSuccess, (progress >= 0.99f) ? 1 : 0)
			};
			FirebaseAnalytics.LogEvent(FirebaseAnalytics.EventLevelEnd, parameters);
		});
	}

	public void PlayLotteryMachine(string machineName, InfiniCoin cost)
	{
		float num = Currency.Log1000(cost);
		// OFFLINE SHIM: Parameter[] construction touches Firebase types whose static
		// OFFLINE SHIM: initializer throws DllNotFoundException when the native lib is
		// OFFLINE SHIM: missing. It must be built INSIDE the delegate so OfflineBackend.Try
		// OFFLINE SHIM: catches it. Outside, the throw escaped the caller (StageClear).
		SafeLog("PlayLotteryMachine", delegate
		{
			Parameter[] parameters = new Parameter[2]
			{
				new Parameter("machineName", machineName),
				new Parameter("cost", num)
			};
			FirebaseAnalytics.LogEvent("PlayLotteryMachine", parameters);
		});
	}

	public void AccountCreated()
	{
		SafeLog("CreateAccount", delegate
		{
			FirebaseAnalytics.LogEvent("CreateAccount");
		});
	}

	private void EarnVirtualCurrency(string currencyName, InfiniCoin earn)
	{
		float num = Currency.Log1000(earn);
		// OFFLINE SHIM: Parameter[] construction touches Firebase types whose static
		// OFFLINE SHIM: initializer throws DllNotFoundException when the native lib is
		// OFFLINE SHIM: missing. It must be built INSIDE the delegate so OfflineBackend.Try
		// OFFLINE SHIM: catches it. Outside, the throw escaped the caller (StageClear).
		SafeLog("EarnVirtualCurrency", delegate
		{
			Parameter[] parameters = new Parameter[2]
			{
				new Parameter(FirebaseAnalytics.ParameterVirtualCurrencyName, currencyName),
				new Parameter("value", num)
			};
			FirebaseAnalytics.LogEvent(FirebaseAnalytics.EventEarnVirtualCurrency, parameters);
		});
	}

	private void SpendVirtualCurrency(string currencyName, InfiniCoin earn)
	{
		float num = Currency.Log1000(earn);
		// OFFLINE SHIM: Parameter[] construction touches Firebase types whose static
		// OFFLINE SHIM: initializer throws DllNotFoundException when the native lib is
		// OFFLINE SHIM: missing. It must be built INSIDE the delegate so OfflineBackend.Try
		// OFFLINE SHIM: catches it. Outside, the throw escaped the caller (StageClear).
		SafeLog("SpendVirtualCurrency", delegate
		{
			Parameter[] parameters = new Parameter[2]
			{
				new Parameter(FirebaseAnalytics.ParameterVirtualCurrencyName, currencyName),
				new Parameter("value", num)
			};
			FirebaseAnalytics.LogEvent(FirebaseAnalytics.EventSpendVirtualCurrency, parameters);
		});
	}
}
