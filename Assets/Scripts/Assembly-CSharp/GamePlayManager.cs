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
	private int attemptVersion;
	private int attemptLevel;
	private bool attemptActive;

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

	// Persisted by GameModeSelectSwitch on every toggle change; 0 means endless.
	public static bool IsEndlessSelected => PlayerPrefs.GetInt("SelectBoxGameMode", 1) == 0;

	public static void SetStageLevel(int level)
	{
		// The settled server verdict sets the next level while the clear outro is still
		// playing; invalidating here would pause the player and reset the state mid-flight.
		if (StageLevel != level && Instance && CurrentState != GameState.LevelClear) Instance.InvalidateAttempt();
		StageLevel = level;
	}

	// Not random despite the name: advances to the first uncleared level.
	// Server-owned only. Counting local clears lets the client request a level the
	// server has not cleared, and run.start then forces its own level back -- so the
	// stage geometry and the server replay disagree and every segment is rejected.
	public static void SetNextRandomLevel()
	{
		SetStageLevel(GetClearedLevel() + 1);
	}

	// Highest ranked level cleared this session. Next-stage selection cannot wait
	// only on the server verdict, or a lagging/rejected settlement replays it.
	public static int LocallyClearedLevel { get; private set; }

	// The server owns progress. The local value is only a cache for offline play
	// and is never allowed to exceed what the server has acknowledged.
	public static int GetClearedLevel()
	{
		if (_clearedLevel == -1)
		{
			_clearedLevel = PlayerPrefs.GetInt("ClearedStage", 0);
		}
		if (!Application.isPlaying)
		{
			return _clearedLevel;
		}
		int authoritative = RankedApi.Instance.ServerClearedLevel;
		if (authoritative < 0)
		{
			return _clearedLevel;
		}
		if (authoritative != _clearedLevel)
		{
			_clearedLevel = authoritative;
			PlayerPrefs.SetInt("ClearedStage", _clearedLevel);
			PlayerPrefs.Save();
		}
		return _clearedLevel;
	}

	// True until the server has told us where the player actually is.
	public static bool ProgressPending => Application.isPlaying && RankedApi.Instance.ServerClearedLevel < 0;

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
			SetNextRandomLevel();
			return;
		}
		SetStageLevel(StageLevel + 1);
	}

	private void Awake()
	{
		Instance = this;
		CurrentState = GameState.Prepare;
		playerController = Instantiate(playerPrefab, new Vector3(0f, 1f, 0f), Quaternion.identity).GetComponent<PlayerController>();
		playerController.Pause();
	}

	private void InvalidateAttempt()
	{
		attemptVersion++;
		attemptActive = false;
		if (playerController) playerController.Pause();
		if (Instance == this) CurrentState = GameState.Prepare;
	}

	private void OnDestroy()
	{
		InvalidateAttempt();
		if (Instance == this) Instance = null;
	}

	private void OnDisable()
	{
		InvalidateAttempt();
	}

	public void SuspendForSceneTransition()
	{
		InvalidateAttempt();
		playerController.Pause();
	}

	private void Start()
	{
		PrepareGame();
	}

	private void PrepareBananaRush()
	{
		BananaRushValue.StartBananaRush();
		BananaRushValue.ResetPickups();
		stage = Instantiate(bananaRushStagePrefab).GetComponent<ChunkController>();
		stage.GetComponent<ChunkController>().Initialize(StageLevel);
	}

	// Banana Rush earnings only exist locally until this commits them, otherwise the
	// next authoritative wallet refresh wipes them.
	private void ClaimBananaRushPickups()
	{
		if (StageLevel != -1) return;
		int pickups = BananaRushValue.Pickups;
		BananaRushValue.ResetPickups();
		if (pickups <= 0) return;
		RankedApi.Instance.ClaimBananaPickups(pickups, failure =>
		{
			// The claim is idempotent and replays from saved state, so a transient
			// failure is not something the player has to act on.
			if (!string.IsNullOrEmpty(failure)) Debug.LogWarning("Banana Rush payout deferred: " + failure);
		});
	}

	public void StartSeedLevelWithoutLoadScene()
	{
		InvalidateAttempt();
		CurrentState = GameState.Prepare;
		playerController.Pause();
		playerController.Restart();
		// Replaying in-place still needs its own server run; the previous one is settled.
		RankedApi.Instance.StartRun(StageLevel, delegate(RankedApi.RunChallenge challenge, string failure)
		{
			if (failure != null || challenge == null)
			{
				GorillaEye.Abandon();
				PopupUI.ShowToast(string.IsNullOrEmpty(failure)
					? "Couldn't start the level. Please try again."
					: failure);
				return;
			}
			GorillaEye.Begin(challenge.run_id, challenge.SeedValue, challenge.tick_rate, challenge.segment_ticks);
			stage.Initialize(StageLevel);
			UIManager.Instance.ShowGamePlayUi();
			GameStart();
		});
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
		if (CurrentState == GameState.GameOver || CurrentState == GameState.LevelClear) return;
		InvalidateAttempt();
		CurrentState = GameState.GameOver;
		OnGameOver.Invoke();
		if (GorillaEyeRecorder.Instance != null) GorillaEyeRecorder.Instance.Flush(true);
		ClaimBananaRushPickups();
		AudioManager.Instance.StopBgm();
		AudioManager.Instance.PlayGameOverBgm();
		if (StageLevel == 0)
		{
			Score.SetBestScore();
			RankedApi.Instance.SubmitEndlessScore((int)Score.GetScore(), failure =>
			{
				if (!string.IsNullOrEmpty(failure)) PopupUI.ShowToast("Score submission failed: " + failure);
			});
		}
		int failedVersion = attemptVersion;
		DOVirtual.DelayedCall(2f, delegate
		{
			if (!this || Instance != this || !isActiveAndEnabled || attemptVersion != failedVersion || CurrentState != GameState.GameOver) return;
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
		Debug.Log(string.Format("FGDEBUG StageClear state={0} stage={1} attemptActive={2} attemptLevel={3} gorillaEyeActive={4}",
			CurrentState, StageLevel, attemptActive, attemptLevel, GorillaEye.Active));
		// Banana Rush runs at StageLevel -1, so it must clear too; only endless (0) has no goal.
		if (CurrentState != GameState.PlayingLevelMode || (StageLevel < 1 && StageLevel != -1) || !attemptActive || attemptLevel != StageLevel)
		{
			return;
		}
		CurrentState = GameState.LevelClear;
		attemptActive = false;
		attemptVersion++;
		if (GorillaEyeRecorder.Instance != null) GorillaEyeRecorder.Instance.Flush(true);
		MMVibrationManager.Haptic(HapticTypes.Success);
		if (StageLevel > GetClearedLevel())
		{
			AnalyticsEvent.LevelComplete("levelMode", StageLevel);
			FirebaseAnalyticsManager.Instance.LevelModeEnd(StageLevel, 1f);
		}
		AchievementManager.Instance.SendPlay();
		CurrentState = GameState.LevelClear;
		if (StageLevel >= 1 && StageLevel > LocallyClearedLevel)
		{
			LocallyClearedLevel = StageLevel;
		}
		ClaimBananaRushPickups();
		OnLevelCleared.Invoke(StageLevel);
	}

	public void PrepareGame()
	{
		InvalidateAttempt();
		playerController.Pause();
		// Rewind the camera before Restart: the player and every chunk are placed
		// relative to it, and it only ever moves forward.
		if (CameraController.Instance != null) CameraController.Instance.ResetToStart();
		// Without this the previous level's _simZ is still past the new goal, so the
		// next level clears on its first tick.
		playerController.Restart();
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
		if (!isActiveAndEnabled || Instance != this || CurrentState != GameState.Prepare || attemptActive) return;
		InvalidateAttempt();
		CurrentState = GameState.Prepare;
		playerController.Pause();
		attemptLevel = StageLevel;
		BeginPlaying();
	}

	private void BeginPlaying()
	{
		// Banana Rush (-1) and endless (0) are not server-validated yet.
		if (StageLevel >= 1 && !GorillaEye.Active)
		{
			Debug.LogError("GorillaEye: level mode started without a server seed; level generation is not validatable.");
		}
		attemptActive = true;
		attemptLevel = StageLevel;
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
