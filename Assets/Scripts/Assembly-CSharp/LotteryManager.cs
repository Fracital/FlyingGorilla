using System.Collections.Generic;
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

	private const int CasinoMachineType = 1;

	private static bool _isPopping;

	private const string HighestGradeKey = "HighestGrade";

	private const string LastGradeKey = "LastGrade";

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
		// Existing saves only have LastGrade, so seed the highest from it.
		CurrentMachineGrade = PlayerPrefs.GetInt(HighestGradeKey, PlayerPrefs.GetInt(LastGradeKey, 0));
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
			GameMachineType = CasinoMachineType;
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
		CurrentMachineGrade = Mathf.Max(CurrentMachineGrade, PlayerPrefs.GetInt(HighestGradeKey, 0));
		while (CurrentMachineGrade > 0 && Inventory.Gold.Value <= currentMachine.TryCost(CurrentMachineGrade))
		{
			CurrentMachineGrade--;
		}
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
		PlayerPrefs.SetInt(LastGradeKey, CurrentMachineGrade);
		if (CurrentMachineGrade > PlayerPrefs.GetInt(HighestGradeKey, 0))
		{
			PlayerPrefs.SetInt(HighestGradeKey, CurrentMachineGrade);
		}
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
