using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(-10000000)]
public class UIManager : MonoBehaviour
{
	public static UIManager Instance;

	[Header("Views")]
	public GamePlayView gamePlayView;

	public UIView gameOverViewOverlay;

	public GameOverView gameOverView;

	public StageClearView stageClearView;

	public UIView mainView;

	public LotteryView lotteryView;

	public UIView howToPlayView;

	public ExpGroup expGroup;

	public UIView tabView;

	[Header("HowToPlayCanvas")]
	public Button startButton;

	public AudioClip GorillaRoar;

	public AudioClip TobeGorillaVoice;

	public AudioClip flyingGorillaVoiceJp;

	public string shareText;

	private AudioSource audioSource;

	private bool isAdShowedInThisScene;

	private bool isLoadingLevel;

	private static Canvas[] _canvases;

	public GameObject exclamationPrefab;

	// v3.10 ships this as a tautology: once the first test fails the second cannot, so it is always true.
	public static bool IsGamePad => Application.platform != RuntimePlatform.Android || Application.platform != RuntimePlatform.IPhonePlayer;

	private void Awake()
	{
		if (Instance == null)
		{
			Instance = this;
			DontDestroyOnLoad(gameObject);
		}
		else
		{
			DestroyImmediate(gameObject);
		}
	}

	private void Start()
	{
		audioSource = GetComponent<AudioSource>();
	}

	// GAMEPLAY CHANGE (no v3.10 counterpart): Space activates the primary on-screen action.
	// Requested by the user for desktop/Web play. Delete this method to restore v3.10 input exactly.
	private void Update()
	{
		// Space, middle click in mouse mode, or pressing left + right click at the same time triggers the primary action.
		bool primaryDown = Input.GetKeyDown(KeyCode.Space)
			|| (Settings.MouseMode && Input.GetMouseButtonDown(2))
			|| (Input.GetMouseButton(0) && Input.GetMouseButton(1) && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)));
		if (!primaryDown)
		{
			return;
		}
		// A load is already in flight; GameController.CurrentState lags behind it for several frames.
		if (isLoadingLevel)
		{
			return;
		}
		// Every branch below starts a run, so the keyboard/mouse shortcut has to respect
		// the same locks as the on-screen buttons it stands in for.
		if (GamePlayManager.ProgressPending
			|| (RankedApi.Instance != null && (RankedApi.Instance.RunActive || RankedApi.Instance.SettlementPending)))
		{
			return;
		}
		// End of a cleared level: advance to the next stage.
		if (GamePlayManager.CurrentState == GameState.LevelClear)
		{
			StartNextStage();
			return;
		}
		// Death: same action as the on-screen retry button, once that button is up.
		if (GamePlayManager.CurrentState == GameState.GameOver)
		{
			if (gameOverView != null && gameOverView.gameObject.activeInHierarchy)
			{
				Retry();
			}
			return;
		}
		// Pre-round "how to play" prompt: begin the run.
		if (startButton != null && startButton.gameObject.activeInHierarchy
			&& GamePlayManager.CurrentState == GameState.Prepare)
		{
			OnStartGameButtonClicked();
			return;
		}
		// Title menu: same action as the level start button.
		if (GameController.CurrentState == MainState.Title)
		{
			SettingView settingView = FindAnyObjectByType<SettingView>();
			if (settingView != null && settingView.gameObject.activeInHierarchy)
			{
				return;
			}
			GamePlayManager.SetNextRandomLevel();
			PrepareLevel();
		}
	}

	public void PrepareLevel()
	{
		// Starting before the previous run commits loses its rewards and replays the same stage.
		if (isLoadingLevel || GamePlayManager.ProgressPending || RankedApi.Instance.RunActive || RankedApi.Instance.SettlementPending)
		{
			return;
		}
		isLoadingLevel = true;
		if (GamePlayManager.Instance) GamePlayManager.Instance.SuspendForSceneTransition();
		// A level load supersedes a pending casino entry; left set, it reopens the casino on the next Title load.
		TitleManager.IsShowLottery = false;
		// Banana Rush must override the stage before the run is requested; it is not server-validated.
		if (BananaRushValue.Percent >= 100f)
		{
			GamePlayManager.SetStageLevel(-1);
		}
		else if (GamePlayManager.StageLevel == -1)
		{
			// Banana Rush parks the stage at -1 and only spends the meter, so without
			// this every later entry would re-enter Banana Rush forever.
			GamePlayManager.SetNextRandomLevel();
		}
		AcquireRunThenLoad();
	}

	// Every level-mode entry point funnels through here, so the seed is in hand
	// before LoadGamePlayScene builds the level geometry from it.
	private void AcquireRunThenLoad()
	{
		int level = GamePlayManager.StageLevel;
		if (level < 1)
		{
			GorillaEye.Abandon();
			BeginLoadingLevel();
			return;
		}
		RankedApi.Instance.StartRun(level, delegate(RankedApi.RunChallenge challenge, string failure)
		{
			if (failure != null || challenge == null)
			{
				// No validated run means no run at all; GorillaEye is not optional.
				GorillaEye.Abandon();
				PopupUI.ShowToast(string.IsNullOrEmpty(failure)
					? "Couldn't start the level. Please try again."
					: failure);
				isLoadingLevel = false;
				return;
			}
			GorillaEye.Begin(challenge.run_id, challenge.SeedValue, challenge.tick_rate, challenge.segment_ticks);
			BeginLoadingLevel();
		});
	}

	private void BeginLoadingLevel()
	{
		if (!isAdShowedInThisScene)
		{
			isAdShowedInThisScene = true;
			AdController.AddInterstitialAdPointWithScore(Score.GetScore());
		}
		audioSource.PlayOneShot((Application.systemLanguage == SystemLanguage.Japanese) ? flyingGorillaVoiceJp : TobeGorillaVoice);
		StartCoroutine("LoadGamePlayScene");
	}

	private IEnumerator LoadGamePlayScene()
	{
		howToPlayView.Show();
		tabView.Hide();
		yield return GameController.Instance.StartCoroutine("LoadGameScene");
		yield return new WaitForSeconds(0.1f);
		startButton.gameObject.SetActive(true);
		gamePlayView.Show();
		isAdShowedInThisScene = false;
		isLoadingLevel = false;
	}

	public void OnStartGameButtonClicked()
	{
		if (GamePlayManager.CurrentState != GameState.Prepare)
		{
			return;
		}
		if (GamePlayManager.Instance != null)
		{
			howToPlayView.Hide();
			ShowGamePlayUi();
			GamePlayManager.Instance.GameStart();
			AudioManager.PlayOneShot(GorillaRoar);
		}
		else
		{
			Debug.LogError("GamePlayManager was not found");
		}
	}

	public void ShowGamePlayUi()
	{
		mainView.Hide();
		tabView.Hide();
		HideGameResultUi();
		gamePlayView.Show();
	}

	public void Retry()
	{
		PrepareLevel();
	}

	public void StartNextStage()
	{
		// Settlement is what advances the stage; incrementing here too skipped a level
		// and could advance on a run the server never credited.
		PrepareLevel();
	}

	public void StartEndlessMode()
	{
		GamePlayManager.SetStageLevel(0);
		PrepareLevel();
	}

	public void HideGameResultUi()
	{
		gameOverView.Hide();
		gameOverViewOverlay.Hide();
		stageClearView.Hide();
	}

	public void ShowTitle()
	{
		GameController.Instance.LoadTitle();
	}

	public void ShowLottery()
	{
		HideGameResultUi();
		GameController.Instance.LoadLotteryScene();
	}

	// v3.10 folds this onto HideGameResultUi; it never actually shows the lottery view.
	private void ShowLotteryUi()
	{
		HideGameResultUi();
	}

	private void HideLotteryUi()
	{
		lotteryView.Hide();
	}

	public void ShowGorillaSkinSelect()
	{
		Hide();
		GameController.Instance.LoadSkinSelectScene();
	}

	public void Hide()
	{
		gamePlayView.Hide();
		HideGameResultUi();
		stageClearView.Hide();
		mainView.Hide();
		lotteryView.Hide();
		howToPlayView.Hide();
	}

	public void ShowTitleUi()
	{
		mainView.Show();
		HideGameResultUi();
	}

	public void QuitLottery()
	{
		TitleManager.Instance.ShowGorilla();
		HideLotteryUi();
		ShowTitleUi();
		AdController.AddInterstitialAdPoint(1f);
	}

	public void ShowLevelClearView()
	{
	}

	public void ShowGameOverView()
	{
		gamePlayView.Hide();
		tabView.Show();
		gameOverView.Show();
		gameOverViewOverlay.Show();
		mainView.Show();
	}
}
