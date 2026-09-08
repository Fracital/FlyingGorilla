using DG.Tweening;
using EasyMobile;
using GR_InfiniCoin;
using MoreMountains.NiceVibrations;
using UnityEngine;
using UnityEngine.Analytics;
using UnityEngine.Events;

public class GamePlayManager : MonoBehaviour
{
	public static GamePlayManager Instance;

	private static int _clearedLevel = -1;

	// LEVEL EDITOR (no v3.10 counterpart): upper bound for the settings level field.
	public const int MaxClearedLevel = 999999;

	public ChunkController[] chunkControllerPrefabs;

	public GameObject bananaRushStagePrefab;

	public ChunkController stage;

	public GameObject playerPrefab;

	private PlayerController playerController;

	private float gorillaStartPosition;

	public static InfiniCoin startGold;

	public static IntUnityEvent OnLevelCleared = new IntUnityEvent();

	public static UnityEvent OnGameOver = new UnityEvent();

	public static IntUnityEvent OnGameStart = new IntUnityEvent();

	private static GameState s_currentState = GameState.Prepare;

	public static int StageLevel { get; private set; }

	public static GameState CurrentState
	{
		get
		{
			return s_currentState;
		}
		private set
		{
			s_currentState = value;
		}
	}

	public static void SetStageLevel(int level)
	{
		StageLevel = level;
	}

	// Not random despite the name: advances to the first uncleared level.
	public static void SetNextRandomLevel()
	{
		StageLevel = GetClearedLevel() + 1;
	}

	public static int GetClearedLevel()
	{
		if (_clearedLevel == -1)
		{
			_clearedLevel = PlayerPrefs.GetInt("ClearedStage", 0);
		}
		return _clearedLevel;
	}

	// LEVEL EDITOR (no v3.10 counterpart): lets the settings panel read/write the
	// cleared-stage progress directly. Writes through to PlayerPrefs so it survives offline.
	public static void SetClearedLevel(int level)
	{
		_clearedLevel = Mathf.Clamp(level, 0, MaxClearedLevel);
		PlayerPrefs.SetInt("ClearedStage", _clearedLevel);
		PlayerPrefs.Save();
	}

	public static void StageLevelUp()
	{
		// BUGFIX (deviates from v3.10): Banana Rush parks StageLevel at -1 and
		// nothing resets it, so a bare ++ landed on 0 -- which PrepareGame treats as
		// endless mode. Advancing from Banana Rush therefore dumped the player into
		// infinite mode instead of the next stage. StageLevel also defaults to 0, so
		// the same guard covers advancing before any level was selected.
		if (StageLevel < 1)
		{
			StageLevel = GetClearedLevel() + 1;
			return;
		}
		StageLevel++;
	}

	private void Awake()
	{
		Instance = this;
		playerController = Instantiate(playerPrefab, new Vector3(0f, 1f, 0f), Quaternion.identity).GetComponent<PlayerController>();
		if (GameController.Instance)
		{
			playerController.Pause();
		}
	}

	private void Start()
	{
		PrepareGame();
	}

	private void PrepareBananaRush()
	{
		BananaRushValue.StartBananaRush();
		stage = Instantiate(bananaRushStagePrefab).GetComponent<ChunkController>();
		stage.GetComponent<ChunkController>().Initialize(StageLevel);
	}

	public void StartSeedLevelWithoutLoadScene()
	{
		CurrentState = GameState.PlayingLevelMode;
		playerController.Restart();
		stage.Initialize(StageLevel);
		UIManager.Instance.ShowGamePlayUi();
		GameStart();
	}

	public float GorillaFlightDistance()
	{
		return playerController.transform.position.z - gorillaStartPosition;
	}

	private void PrepareEndlessMode()
	{
		Score.ResetScore();
		stage = Instantiate(chunkControllerPrefabs[0]);
		stage.Initialize(0);
	}

	private void PrepareSeedStage()
	{
		Score.ResetScore();
		stage = Instantiate(chunkControllerPrefabs[chunkControllerPrefabs.Length - 1]);
		stage.Initialize(StageLevel);
	}

	public void GameOver()
	{
		CurrentState = GameState.GameOver;
		OnGameOver.Invoke();
		AudioManager.Instance.StopBgm();
		AudioManager.Instance.PlayGameOverBgm();
		if (StageLevel == 0)
		{
			Score.SetBestScore();
			if (PlayfabAuth.IsLoggedIn())
			{
				PlayFabSendScore.PostEndlessModeScore((int)Score.GetScore());
			}
			else
			{
				PopupUI.ShowToast("Must be logged in to send score!");
			}
		}
		DOVirtual.DelayedCall(2f, delegate
		{
			UIManager.Instance.ShowGameOverView();
			AchievementManager.Instance.SendPlay();
			// v3.10 fires this twice per game over: once here, then again inside the mode branch below.
			AnalyticsEvent.LevelFail((StageLevel != 0) ? "levelMode" : "endlessMode", StageLevel);
			if (StageLevel == 0)
			{
				AnalyticsEvent.LevelFail("endlessMode", StageLevel);
				FirebaseAnalyticsManager.Instance.SendEndlessModeScore((int)Score.GetScore());
			}
			else if (StageLevel >= 1)
			{
				AnalyticsEvent.LevelFail("levelMode", StageLevel);
				FirebaseAnalyticsManager.Instance.LevelModeEnd(StageLevel, ProgressBar.progress);
			}
		});
	}

	public void StageClear()
	{
		if (CurrentState == GameState.GameOver)
		{
			return;
		}
		MMVibrationManager.Haptic(HapticTypes.Success);
		if (StageLevel > _clearedLevel)
		{
			_clearedLevel = StageLevel;
			PlayerPrefs.SetInt("ClearedStage", _clearedLevel);
			AnalyticsEvent.LevelComplete("levelMode", _clearedLevel);
			FirebaseAnalyticsManager.Instance.LevelModeEnd(_clearedLevel, 1f);
			PlayFabSendScore.PostLevelModeResult(_clearedLevel);
			if (GameServices.IsInitialized())
			{
				GameServices.ReportScore(_clearedLevel, "Level");
			}
		}
		AchievementManager.Instance.SendPlay();
		CurrentState = GameState.LevelClear;
		OnLevelCleared.Invoke(StageLevel);
	}

	public void PrepareGame()
	{
		if (StageLevel == -1)
		{
			PrepareBananaRush();
		}
		else if (StageLevel != 0)
		{
			PrepareSeedStage();
		}
		else
		{
			PrepareEndlessMode();
		}
		AudioManager.Instance.StopBgm();
		CurrentState = GameState.Prepare;
	}

	public void GameStart()
	{
		CurrentState = ((StageLevel != 0) ? GameState.PlayingLevelMode : GameState.PlayingEndless);
		Score.ResetScore();
		startGold = Inventory.Gold.Value;
		playerController.SetPlayerInitialSpeed(StageLevel);
		playerController.Resume();
		gorillaStartPosition = playerController.transform.position.z;
		OnGameStart.Invoke(StageLevel);
		AudioManager.Instance.PlayGameBgm();
		AnalyticsEvent.LevelStart((StageLevel != 0) ? "levelMode" : "endlessMode", StageLevel);
		if (StageLevel != 0)
		{
			if (StageLevel >= 1)
			{
				FirebaseAnalyticsManager.Instance.LevelModeStart(StageLevel);
			}
		}
		else
		{
			FirebaseAnalyticsManager.Instance.EndlessModeStart();
		}
	}
}
