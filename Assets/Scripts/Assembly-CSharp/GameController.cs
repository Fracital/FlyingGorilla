using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.SceneManagement;

public class GameController : MonoBehaviour
{
	public static GameController Instance;

	private static MainState _currentState = MainState.Title;

	public static OnGameStateChanged OnGameStateChanged = new OnGameStateChanged();

	public static UnityEvent OnTitleLoaded = new UnityEvent();

	public AudioManager audioManager;

	public GameObject gatchaUiPrefab;

	public static MainState CurrentState
	{
		get
		{
			return _currentState;
		}
		private set
		{
			_currentState = value;
			OnGameStateChanged.Invoke(value);
			// Re-reads the field, so a listener that reassigns state during Invoke suppresses this.
			if (_currentState == MainState.Title)
			{
				OnTitleLoaded.Invoke();
			}
		}
	}

	private void Awake()
	{
		if (Instance)
		{
			Destroy(gameObject);
		}
		else
		{
			Instance = this;
			DontDestroyOnLoad(gameObject);
			EnhancedTouchSupport.Enable();
			audioManager.Initialize();
			BananaRushValue.Initialize();
		}
	}

	public void LoadTitle()
	{
		// Returns early from InGame too, so this cannot bring you back to the title from gameplay.
		if (CurrentState == MainState.Title || CurrentState == MainState.InGame)
		{
			return;
		}
		if (CurrentState == MainState.Lottery)
		{
			TitleManager.Instance.ShowGorilla();
			CurrentState = MainState.Title;
			AudioManager.Instance.PlayTitleBgm();
			return;
		}
		// v3.10 dead branch: the InGame early return above makes this test unreachable.
		if (CurrentState == MainState.InGame)
		{
			AudioManager.Instance.PlayTitleBgm();
		}
		SceneManager.LoadScene("Title");
		CurrentState = MainState.Title;
	}

	public void LoadSkinSelectScene()
	{
		if (CurrentState != MainState.SkinSelect)
		{
			CurrentState = MainState.SkinSelect;
			AudioManager.Instance.PlayTitleBgm();
			SceneManager.LoadScene("GorillaSkinSelect");
		}
	}

	public void LoadLotteryScene()
	{
		if (CurrentState == MainState.Title)
		{
			TitleManager.Instance.ShowLottery();
		}
		else
		{
			TitleManager.IsShowLottery = true;
			SceneManager.LoadScene("Title");
			AudioManager.Instance.PlayTitleBgm();
			CurrentState = MainState.Title;
		}
		CurrentState = MainState.Lottery;
	}

	public IEnumerator LoadGameScene()
	{
		yield return SceneManager.LoadSceneAsync("GamePlay");
		CurrentState = MainState.InGame;
	}
}
