using MoreMountains.NiceVibrations;
using UnityEngine;

public static class Settings
{
	public static bool TapToMove;

	// MOUSE MODE (no v3.10 counterpart): desktop/Web control scheme -- left click steers
	// left, right click steers right, middle click starts. Takes precedence over TapToMove.
	public static bool MouseMode;

	public static int graphicValue;

	public static float controlSensitivity;

	public static bool Vibration;

	// BUGFIX (no v3.10 counterpart): the display name was PlayFab-only, so it was
	// lost whenever the backend was unreachable. Persist it locally too.
	public static string PlayerName;

	// FPS SELECTOR (no v3.10 counterpart): v3.10 probed PlayerPrefs.HasKey("FrameRate")
	// and discarded the result, and no shipped script ever assigned
	// Application.targetFrameRate -- so Android ran at Unity's 30 FPS default. The newer
	// build exposes this through TargetFramerateSettingInfo; this is the same behaviour
	// rebuilt in the v3.10 export's own idiom, reusing the original "FrameRate" key.
	public const int MinFrameRate = 30;

	public const int MaxFrameRate = 240;

	public static int FrameRate;

	static Settings()
	{
		FrameRate = PlayerPrefs.HasKey("FrameRate")
			? Mathf.Clamp(PlayerPrefs.GetInt("FrameRate"), MinFrameRate, MaxFrameRate)
			: CalculateDefaultFrameRate();
		TapToMove = PlayerPrefs.GetInt("TapToMove", 1) == 1;
		MouseMode = PlayerPrefs.GetInt("MouseMode", 0) == 1;
		graphicValue = PlayerPrefs.GetInt("GraphicValue", 1);
		controlSensitivity = PlayerPrefs.GetFloat("ControlSensitivity", 0.5f);
		Vibration = PlayerPrefs.GetInt("Vibration", 1) == 1;
		PlayerName = PlayerPrefs.GetString("PlayerName", string.Empty);
		MMVibrationManager.SetHapticsActive(Vibration);
		ApplyFrameRate();
	}

	private static int CalculateDefaultFrameRate()
	{
		double refreshRate = Screen.currentResolution.refreshRateRatio.value;
		if (double.IsNaN(refreshRate) || double.IsInfinity(refreshRate) || refreshRate <= 0.0)
		{
			refreshRate = 60.0;
		}
		return Mathf.Clamp(Mathf.RoundToInt((float)refreshRate), MinFrameRate, MaxFrameRate);
	}

	// Touching the class runs the static constructor, so the cap is applied before the
	// first scene loads even if no other script has read Settings yet.
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void InitializeOnLoad()
	{
		ApplyFrameRate();
	}

	public static void SetFrameRate(int value)
	{
		FrameRate = Mathf.Clamp(value, MinFrameRate, MaxFrameRate);
		ApplyFrameRate();
		FinishSetting();
		// v3.10's Save() never flushes; the framerate choice must survive a hard kill.
		PlayerPrefs.Save();
	}

	// vSync overrides Application.targetFrameRate entirely, and the Android quality tier
	// ships vSyncCount: 1, so the cap is a no-op until vSync is switched off here.
	public static void ApplyFrameRate()
	{
		QualitySettings.vSyncCount = 0;
		Application.targetFrameRate = FrameRate;
	}

	public static void FinishSetting()
	{
		Save();
	}

	private static void Save()
	{
		PlayerPrefs.SetInt("TapToMove", TapToMove ? 1 : 0);
		PlayerPrefs.SetInt("MouseMode", MouseMode ? 1 : 0);
		PlayerPrefs.SetInt("GraphicValue", graphicValue);
		PlayerPrefs.SetFloat("ControlSensitivity", controlSensitivity);
		PlayerPrefs.SetInt("Vibration", Vibration ? 1 : 0);
		PlayerPrefs.SetString("PlayerName", PlayerName ?? string.Empty);
		PlayerPrefs.SetInt("FrameRate", FrameRate);
	}
}
