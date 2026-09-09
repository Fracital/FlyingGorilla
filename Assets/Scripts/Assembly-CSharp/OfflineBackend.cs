using System;
using System.Collections.Generic;
using UnityEngine;

// ===========================================================================
// OFFLINE SHIM -- DELIBERATE DEVIATION FROM v3.10
// ===========================================================================
// v3.10 assumed Firebase Remote Config and PlayFab were always reachable and
// read them without guards. The live backends for this title no longer accept
// the v3.10 credentials, so every read either throws or hangs.
//
// This class centralises "backend unavailable" handling so the restoration can
// proceed offline. It exists ONLY as scaffolding:
//   * Nothing here corresponds to code in libil2cpp.so.
//   * Every call site that routes through it is tagged "OFFLINE SHIM".
//   * Deleting this file and reverting those tagged lines restores exact
//     v3.10 call semantics.
//
// The fallback table below mirrors RemoteConfigManager.InitializeFirebaseRemoteConfig
// exactly, so offline values equal the defaults v3.10 shipped. Keep them in sync.
// ===========================================================================
public static class OfflineBackend
{
	private static readonly Dictionary<string, object> Defaults = new Dictionary<string, object>
	{
		{ "GameMachineType", 1L },
		{ "Survey", true },
		{ "AdFrequency", 2.5 },
		{ "AdScoreDivide", 100.0 },
		{ "LevelModeSpeed0", 25.0 },
		{ "LevelModeSpeed10", 30.0 },
		{ "LevelModeSpeed20", 25.0 },
		{ "LevelModeSpeed30", 30.0 },
		{ "LevelModeSpeed40", 40.0 },
		{ "LevelModeSpeed50", 60.0 },
		{ "EndlessModeStartSpeed", 25.0 },
		{ "EndlessModeStartSpeedUp", 0.8 },
		{ "EndlessModeSpeedUp", 0.8 },
		{ "EndlessModeObstacleInterval", 14.0 },
		{ "LevelModeObstacleInterval", 14.0 },
		{ "SlotPayoutMultiplierBase", 0.95 }
	};

	private static readonly HashSet<string> Warned = new HashSet<string>();

	public static bool RemoteConfigOffline { get; private set; }

	public static bool PlayFabOffline { get; private set; }

	// Absence must stay measurable: log each distinct failure once, never silently.
	public static void Warn(string scope, string detail)
	{
		if (Warned.Add(scope))
		{
			Debug.LogWarning("[OfflineBackend] " + scope + " unavailable, using offline fallback. " + detail);
		}
	}

	public static void MarkPlayFabOffline(string detail)
	{
		PlayFabOffline = true;
		Warn("PlayFab", detail);
	}

	public static void MarkPlayFabOnline()
	{
		PlayFabOffline = false;
	}

	private static Dictionary<string, string> RemoteValues = new Dictionary<string, string>();
	private struct ConfigValue
	{
		public string StringValue;
		public double DoubleValue { get { return double.Parse(StringValue, System.Globalization.CultureInfo.InvariantCulture); } }
		public long LongValue { get { return long.Parse(StringValue, System.Globalization.CultureInfo.InvariantCulture); } }
		public bool BooleanValue { get { return bool.Parse(StringValue); } }
	}

	public static bool ApplyConfig(RankedApi.ConfigValue[] values)
	{
		if (values == null) return false;
		var next = new Dictionary<string, string>();
		foreach (var entry in values)
		{
			if (entry == null || string.IsNullOrEmpty(entry.key) || entry.value == null || next.ContainsKey(entry.key)) return false;
			object expected;
			if (Defaults.TryGetValue(entry.key, out expected))
			{
				double number;
				bool flag;
				long integer;
				if (expected is bool) { if (!bool.TryParse(entry.value, out flag)) return false; }
				else if (expected is long) { if (!long.TryParse(entry.value, out integer)) return false; }
				else if (!double.TryParse(entry.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number) || double.IsNaN(number) || double.IsInfinity(number) || number <= 0) return false;
			}
			next.Add(entry.key, entry.value);
		}
		foreach (string key in Defaults.Keys) if (!next.ContainsKey(key)) return false;
		RemoteValues = next;
		RemoteConfigOffline = false;
		return true;
	}

	public static void MarkConfigUnavailable(string reason) { RemoteConfigOffline = true; Warn("RemoteConfig", reason); }

	private static bool TryGet(string key, out ConfigValue value)
	{
		string text;
		bool found = RemoteValues.TryGetValue(key, out text);
		value = new ConfigValue { StringValue = text };
		return found;
	}

	private static T Fallback<T>(string key, T explicitFallback)
	{
		object registered;
		if (Defaults.TryGetValue(key, out registered) && registered is T)
		{
			return (T)registered;
		}
		return explicitFallback;
	}

	public static double GetDouble(string key, double fallback = 0.0)
	{
		ConfigValue value;
		if (TryGet(key, out value))
		{
			try
			{
				return value.DoubleValue;
			}
			catch (Exception ex)
			{
				// An unset key yields an empty string; ConfigValue.DoubleValue then
				// throws FormatException out of Convert.ToDouble.
				RemoteConfigOffline = true;
				Warn("RemoteConfig:" + key, ex.GetType().Name);
			}
		}
		return Fallback(key, fallback);
	}

	public static long GetLong(string key, long fallback = 0L)
	{
		ConfigValue value;
		if (TryGet(key, out value))
		{
			try
			{
				return value.LongValue;
			}
			catch (Exception ex)
			{
				RemoteConfigOffline = true;
				Warn("RemoteConfig:" + key, ex.GetType().Name);
			}
		}
		return Fallback(key, fallback);
	}

	public static bool GetBool(string key, bool fallback = false)
	{
		ConfigValue value;
		if (TryGet(key, out value))
		{
			try
			{
				return value.BooleanValue;
			}
			catch (Exception ex)
			{
				RemoteConfigOffline = true;
				Warn("RemoteConfig:" + key, ex.GetType().Name);
			}
		}
		return Fallback(key, fallback);
	}

	// Returns null when unavailable so callers can fall back to a local asset.
	public static string GetString(string key)
	{
		ConfigValue value;
		if (TryGet(key, out value))
		{
			try
			{
				string s = value.StringValue;
				if (!string.IsNullOrEmpty(s))
				{
					return s;
				}
				Warn("RemoteConfig:" + key, "empty string");
			}
			catch (Exception ex)
			{
				RemoteConfigOffline = true;
				Warn("RemoteConfig:" + key, ex.GetType().Name);
			}
		}
		return null;
	}

	// Wraps a fire-and-forget backend call (analytics, Firestore write, stat post).
	public static void Try(string scope, Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			Warn(scope, ex.GetType().Name + ": " + ex.Message);
		}
	}
}
