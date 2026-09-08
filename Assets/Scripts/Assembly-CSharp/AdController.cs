using EasyMobile;
using Firebase.RemoteConfig;
using GoogleMobileAds.Api.Mediation.IronSource;
using UnityEngine;

public class AdController : MonoBehaviour
{
	private static float _currentShowAdPoint;

	public static float ShowAdPoint = 2.5f;

	private static int _showAdCount;

	private void Start()
	{
		Object.DontDestroyOnLoad(gameObject);
		SentTrackingAuthorizationRequest();
		IronSource.SetConsent(true);
		ShowAdPoint = 2.5f;
		_showAdCount = PlayerPrefs.GetInt("ShowAdCount", 0);
	}

	// Only the non-iOS branch survives in the arm64 build; the UNITY_IOS ATT path is not recoverable.
	private void SentTrackingAuthorizationRequest()
	{
		Debug.Log("Unity iOS Support: App Tracking Transparency status not checked, because the platform is not iOS.");
	}

	public static bool AddInterstitialAdPointWithScore(float score)
	{
		// OFFLINE SHIM: v3.10 read this unguarded; offline it throws FormatException.
		float adScoreDivide = (float)OfflineBackend.GetDouble("AdScoreDivide", 100.0);
		if (adScoreDivide == 0f)
		{
			// OFFLINE SHIM: guard against divide-by-zero if a live config ever returns 0.
			adScoreDivide = 100f;
		}
		return AddInterstitialAdPoint(score / adScoreDivide + 1f);
	}

	public static void ResetAdPoint()
	{
		_currentShowAdPoint = 0f;
	}

	public static bool AddInterstitialAdPoint(float addAdPoint = 1f)
	{
		// OFFLINE SHIM: v3.10 read this unguarded.
		ShowAdPoint = (float)OfflineBackend.GetDouble("AdFrequency", 2.5);
		if (RemoveAds.IsHaving() || Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.OSXEditor)
		{
			return false;
		}
		_currentShowAdPoint += addAdPoint;
		if (_currentShowAdPoint < ShowAdPoint)
		{
			return false;
		}
		if (!Advertising.IsInterstitialAdReady())
		{
			return false;
		}
		AudioManager.Instance.StopBgm();
		Advertising.InterstitialAdCompleted += delegate(InterstitialAdNetwork network, AdPlacement placement)
		{
			if (GamePlayManager.CurrentState != GameState.Prepare)
			{
				AudioManager.Instance.StopBgm();
			}
		};
		Advertising.ShowInterstitialAd();
		ResetAdPoint();
		_showAdCount++;
		// v3.10 calls GetInt here, not SetInt, so the count is never persisted. Preserved as-is.
		PlayerPrefs.GetInt("ShowAdCount", _showAdCount);
		return true;
	}
}
