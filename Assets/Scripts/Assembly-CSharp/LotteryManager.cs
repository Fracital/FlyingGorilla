using System.Collections.Generic;
using DG.Tweening;
using Firebase.RemoteConfig;
using Pinbit.SlotMachine;
using UnityEngine;
using UnityEngine.Serialization;

[DefaultExecutionOrder(2000)]
public class LotteryManager : MonoBehaviour
{
	public struct userAttributes
	{
	}

	public struct appAttributes
	{
		public int clearedLevel;

		public float bestScore;
	}

	private static LotteryManager _instance;

	public GameMachineBase[] machinePrefabs;

	[SerializeField]
	public List<GameObjects> specificObjectsForMachine;

	[HideInInspector]
	public GameMachineBase currentMachine;

	public static int CurrentMachineGrade;

	public UIView surveyPanel;

	[FormerlySerializedAs("ruleText")]
	public LotteryPrizeView lotteryPrizeView;

	public static int GameMachineType;

	private static bool _useLocalMachineType;

	private static bool _survey = true;

	private static bool _isPopping;

	private void OnEnable()
	{
		Random.InitState((int)System.DateTime.Now.Ticks);
	}

	private void Awake()
	{
		_instance = this;
	}

	private void Start()
	{
		CurrentMachineGrade = PlayerPrefs.GetInt("LastGrade", 0);
		if (TitleManager.IsShowLottery)
		{
			OpenCurrentMachine();
		}
	}

	public static void PlayMachine()
	{
		// CASINO FIX: every path below dereferences _instance.currentMachine. If the
		// machine is gone (left the casino, or destroyed by the survey flow) this threw
		// NullReferenceException on each tap instead of simply doing nothing.
		if (!HasMachine())
		{
			return;
		}
		if (_isPopping)
		{
			return;
		}
		if (_survey)
		{
			bool atSurveyOffer = SlotController.PlayCount == 10 && _instance.currentMachine.state == 0;
			bool hasDebugSlot = PlayerPrefs.HasKey("LotteryMachineTypeDebug");
			if (atSurveyOffer && !hasDebugSlot)
			{
				Debug.Log("Show Popup");
				_isPopping = true;
				PopupUI.ShowPopup("Bonus!", "You can try the lottery machine with different settings only 20 times. After using the machine, answer the questionnaire and you will earn a large amount of gold.", new string[1] { "Yes" }).AddListener(delegate
				{
					Destroy(_instance.currentMachine.gameObject);
					_isPopping = false;
					DOVirtual.DelayedCall(0.2f, delegate
					{
						_useLocalMachineType = true;
						PlayerPrefs.SetInt("LotteryMachineOldSlot", GameMachineType);
						PlayerPrefs.SetInt("LotteryMachineTypeDebug", Random.Range(0, 3));
						_instance.OpenCurrentMachine();
						DOVirtual.DelayedCall(0.2f, delegate
						{
							_instance.currentMachine.Play();
						});
					});
				});
			}
			Debug.Log(string.Format("PlayCount:{0}", SlotController.PlayCount));
			if (SlotController.PlayCount == 20 && PlayerPrefs.HasKey("LotteryMachineTypeDebug"))
			{
				PlayerPrefs.DeleteKey("LotteryMachineTypeDebug");
				_instance.surveyPanel.Show();
			}
		}
		_instance.currentMachine.Play();
	}

	public void OpenCurrentMachine()
	{
		// CASINO FIX: _isPopping is a static latch set before the survey popup and
		// cleared only inside its callback. If that flow was interrupted (leaving the
		// casino while it was open) the latch stayed true and PlayMachine was dead for
		// the rest of the process. Entering the casino always clears it.
		_isPopping = false;
		if (!currentMachine)
		{
			// OFFLINE SHIM: both reads were unguarded in v3.10.
			GameMachineType = (int)OfflineBackend.GetLong("GameMachineType", 1L);
			_survey = OfflineBackend.GetBool("Survey", true);
			if (Debug.isDebugBuild || _useLocalMachineType)
			{
				GameMachineType = PlayerPrefs.GetInt("LotteryMachineTypeDebug");
			}
			Debug.Log(string.Format("GameMachineType:{0}", GameMachineType));
			InstantiateGameMachine(GameMachineType);
			for (int i = 0; i < specificObjectsForMachine.Count; i++)
			{
				for (int j = 0; j < specificObjectsForMachine[i].obj.Length; j++)
				{
					GameObject gameObject = specificObjectsForMachine[i].obj[j];
					if (gameObject)
					{
						gameObject.SetActive(i == GameMachineType);
					}
				}
			}
		}
		// CASINO FIX: LotteryView.Instance was dereferenced unguarded.
		if (LotteryView.Instance != null)
		{
			if (GameMachineType != 0)
			{
				LotteryView.Instance.ShowSlotUi();
			}
			else
			{
				LotteryView.Instance.ShowLotteryUi();
			}
		}
		currentMachine.gameObject.SetActive(true);
		// CASINO FIX: registered before SetGrade and de-duplicated. v3.10 added the
		// listener on every open but removed it only once, and registered it AFTER
		// SetGrade -- so a throw in SetGrade left the casino with no leave-listener at
		// all while stacking duplicates on later opens.
		GameController.OnGameStateChanged.RemoveListener(OnLeaveLotteryMachine);
		GameController.OnGameStateChanged.AddListener(OnLeaveLotteryMachine);
		SetGrade();
		AudioManager.Instance.StopBgm();
	}

	private void InstantiateGameMachine(int machineId)
	{
		currentMachine = Object.Instantiate(machinePrefabs[machineId], transform);
		currentMachine.transform.localPosition = Vector3.zero;
		currentMachine.transform.localRotation = Quaternion.identity;
	}

	private void OnLeaveLotteryMachine(MainState state)
	{
		if (state == MainState.Lottery)
		{
			return;
		}
		Debug.Log("Leave Lottery" + state);
		GameController.OnGameStateChanged.RemoveListener(OnLeaveLotteryMachine);
		AudioManager.Instance.StartBgm();
		// CASINO FIX: unguarded before, and the machine was parked mid-spin. SetGrade
		// only rebuilds the payout table when state == 0, so a machine left spinning
		// came back with a stale board on the next visit.
		if ((bool)currentMachine)
		{
			currentMachine.state = 0;
			currentMachine.gameObject.SetActive(false);
		}
	}

	// CASINO FIX: true only when the singleton and its machine are both alive.
	private static bool HasMachine()
	{
		return (bool)_instance && (bool)_instance.currentMachine;
	}

	public static string LevelUpCostText()
	{
		if (!HasMachine())
		{
			return string.Empty;
		}
		return string.Format("{0} G", _instance.currentMachine.GetLevelUpEfficiencyCost());
	}

	public static string TryCostText()
	{
		if (!HasMachine())
		{
			return string.Empty;
		}
		return string.Format("{0} G/try", _instance.currentMachine.TryCost(CurrentMachineGrade));
	}

	public static void OpenNextMachine()
	{
		CurrentMachineGrade++;
		_instance.SetGrade();
	}

	public static void OpenPreviousMachine()
	{
		if (CurrentMachineGrade != 0)
		{
			CurrentMachineGrade--;
			_instance.SetGrade();
		}
	}

	private void SetGrade()
	{
		if (!currentMachine)
		{
			return;
		}
		currentMachine.SetGrade(CurrentMachineGrade);
		CurrentMachineGrade = currentMachine.machineGrade;
		if (LotteryView.Instance != null)
		{
			LotteryView.Instance.ResetUI();
		}
		PlayerPrefs.SetInt("LastGrade", CurrentMachineGrade);
	}

	public static bool IsHavingMachine(int i)
	{
		if (i >= 0 && CurrentMachineGrade >= i)
		{
			return true;
		}
		if (!HasMachine())
		{
			return false;
		}
		bool affordable = _instance.currentMachine.TryCost(i - 1) <= Inventory.BananaValue.Value;
		return i >= 0 && affordable;
	}
}
