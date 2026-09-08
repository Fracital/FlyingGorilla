using System.Collections.Generic;
using GR_InfiniCoin;
using MoreMountains.NiceVibrations;
using Pinbit.SlotMachine;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Serialization;

[DefaultExecutionOrder(-1000)]
public class LotteryWheel : GameMachineBase
{
	public static LotteryWheel Instance;

	public LotteryMachineBody body;

	public Transform exitTransform;

	[FormerlySerializedAs("EfficientText")]
	public TextMeshPro efficientText;

	public Material[] ballMaterials;

	public int CostRateOfGrade = 20;

	public float PrizeRateOfGrade = 18f;

	[SerializeField]
	public GameObject ballPrefab;

	public int LotteryEfficiency;

	public float lotteryCostBase;

	public float lotteryEfficientLevelUpCost;

	public AudioClip hazureSound;

	public AudioClip jackpotSound;

	public AudioClip goodSound;

	private AudioSource audioSource;

	private LotteryManager lotteryManager;

	[HideInInspector]
	public InfiniCoin currentCost;

	public float jpUpPercent;

	public LocalizedString notEnoughGMessage;

	public LocalizedString purchaseCompletedMessage;

	private Queue<GameObject> _ballPool = new Queue<GameObject>();

	private SlotController slotController;

	private float _lastHapticTime;

	private void Awake()
	{
		if (Instance != null)
		{
			Destroy(Instance.gameObject);
		}
		Instance = this;
		slotController = GetComponent<SlotController>();
	}

	private void Start()
	{
		audioSource = GetComponent<AudioSource>();
		body.prizeEmitter.onEmitPrize.AddListener(LotteryManager.PlayMachine);
		if (PlayerPrefs.GetInt("LotteryWheelBonus", 1) == 1)
		{
			Inventory.Gold.Earn(2900);
			PlayerPrefs.SetInt("LotteryWheelBonus", 0);
		}
	}

	public override void SetGrade(int grade)
	{
		machineGrade = grade;
		slotController.SetGrade(grade);
		currentCost = TryCost(grade);
		LotteryEfficiency = PlayerPrefs.GetInt("LotteryEfficiency" + grade);
		ResetEfficientText();
		// v3.10: value unused, but the dereference still throws when the prize view has no cells
		_ = LotteryPrizeView.Instance.payoutCells;
		body.prizeEmitter.emitAngle = 360f / (LotteryEfficiency + 1);
	}

	public bool BuyLotteryEfficiency(bool isFree = false)
	{
		if (!isFree)
		{
			InfiniCoin cost = GetLevelUpEfficiencyCost();
			if (cost > Inventory.Gold.Value)
			{
				PopupUI.ShowToast(LocalizationSafe.Get(notEnoughGMessage));
				return false;
			}
			Inventory.Gold.Value = Inventory.Gold.Value - cost;
			PopupUI.ShowToast(LocalizationSafe.Get(purchaseCompletedMessage));
		}
		else
		{
			PopupUI.ShowToast("(Ad Reward)");
		}
		LotteryEfficiency++;
		PlayerPrefs.SetInt("LotteryEfficiency" + machineGrade, LotteryEfficiency);
		ResetEfficientText();
		body.prizeEmitter.emitAngle = 360f / (LotteryEfficiency + 1);
		return true;
	}

	public override InfiniCoin GetLevelUpEfficiencyCost()
	{
		return currentCost * (lotteryEfficientLevelUpCost * (LotteryEfficiency + 1));
	}

	public override InfiniCoin TryCost(int bet)
	{
		// v3.10: bet is ignored; the parameterless SlotController overload is called
		currentCost = slotController.TryCost();
		return currentCost;
	}

	public override void Play()
	{
		Emit();
	}

	private void ResetEfficientText()
	{
		efficientText.text = LotteryEfficiency.ToString();
	}

	private void Emit()
	{
		if (slotController.moneyPay && slotController.moneyPay.PayMoney())
		{
			slotController.StartSpin();
			slotController.OnSpinEnd();
			int payoutId = slotController.payoutId;
			GameObject ball = CreateBall(payoutId);
			Rigidbody ballBody = ball.GetComponent<Rigidbody>();
			AudioClip clip = ((payoutId == 1) ? jackpotSound : ((payoutId == -1) ? hazureSound : goodSound));
			audioSource.PlayOneShot(clip);
			SetBallPositionAndVelocity(ballBody);
			Vibrate(payoutId);
			FirebaseAnalyticsManager.Instance.PlayLotteryMachine("Wheel", currentCost);
		}
	}

	private void Vibrate(int lot)
	{
		if (lot >= 1 && Time.time - _lastHapticTime >= 0.05f)
		{
			_lastHapticTime = Time.time;
			MMVibrationManager.Haptic(HapticTypes.RigidImpact);
		}
	}

	private GameObject CreateBall(int num)
	{
		GameObject ball = ((_ballPool.Count <= 29) ? Instantiate(ballPrefab) : _ballPool.Dequeue());
		if (num < 0)
		{
			num += ballMaterials.Length;
		}
		ball.GetComponent<Renderer>().material = ballMaterials[num];
		_ballPool.Enqueue(ball);
		return ball;
	}

	private void SetBallPositionAndVelocity(Rigidbody ball)
	{
		Vector3 up = exitTransform.up;
		ball.position = up * 0.3f + exitTransform.position;
		float spread = Random.Range(-0.1f, 0.1f);
		Vector3 forward = exitTransform.forward;
		Vector3 right = exitTransform.right;
		ball.linearVelocity = up + (spread * 0.8f * forward - right * body.handleVelocity * 0.001f);
	}

	public void StopRotation()
	{
		body.handleVelocity = 0f;
	}
}
