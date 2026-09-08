// Shim for the retired Unity Analytics Standard Events library, whose AnalyticsResult return type Unity 6 removed.
// v3.10 call sites and ordering are preserved verbatim; the legacy service is shut down, so the calls are no-ops.
using System.Collections.Generic;

public static class AnalyticsEvent
{
	public static void LevelStart(string levelName, int levelIndex)
	{
	}

	public static void LevelComplete(string levelName, int levelIndex)
	{
	}

	public static void LevelFail(string levelName, int levelIndex)
	{
	}

	public static void LevelUp(string levelName, int levelIndex)
	{
	}

	public static void AdStart(bool rewarded)
	{
	}

	public static void AdComplete(bool rewarded)
	{
	}

	public static void AdOffer(bool rewarded)
	{
	}

	public static void ScreenVisit(string screenName, IDictionary<string, object> eventData)
	{
	}
}
