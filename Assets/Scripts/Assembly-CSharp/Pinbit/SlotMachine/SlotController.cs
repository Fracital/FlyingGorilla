using System.Collections.Generic;
using DG.Tweening;
using Firebase.RemoteConfig;
using GR_InfiniCoin;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class SlotController : GameMachineBase
	{
		public ReelsController reelsController;

		public List<SlotSymbol> symbols;

		public MoneyText moneyPay;

		public AudioClip[] stopSound;

		private int chanceCount;

		private int jackpotCount;

		public ResultPanel resultPanel;

		public ReelJingle jingleAudio;

		public int payoutId;

		public AudioSource soundEffectSource;

		[HideInInspector]
		public EffectController effectController;

		private SlotPayout payout;

		public static int PlayCount;

		private float waitUntilTime;

		private SlotRandom slotRandom;

		private SlotBodyMaterial bodyMaterialSetter;

		private float payoutMultiplierBase = 0.95f;

		[SerializeField]
		private bool autoStop;

		private readonly List<Tween> pendingAutoStops = new List<Tween>();

		private bool requestingSpin;

		private RankedApi.SlotSpinResponse serverSpin;

		private void Awake()
		{
			reelsController.Initialize(symbols.ConvertAll((SlotSymbol s) => s.prefab).ToArray());
			effectController = GetComponent<EffectController>();
			payout = GetComponent<SlotPayout>();
			bodyMaterialSetter = GetComponent<SlotBodyMaterial>();
			moneyPay.Initialize(this);
			Debug.Log(new SymbolsJson().ToJson(symbols));
			// OFFLINE SHIM: v3.10 read both values unguarded and indexed list[i] with no
			// OFFLINE SHIM: length check, so an absent config threw before slotRandom was built.
			payoutMultiplierBase = (float)OfflineBackend.GetDouble("SlotPayoutMultiplierBase", 0.95);
			string symbolSettingsJson = OfflineBackend.GetString("SlotSymbolSettings");
			if (!string.IsNullOrEmpty(symbolSettingsJson))
			{
				List<SlotSymbol> list = new SymbolsJson().FromJson(symbolSettingsJson);
				int overwriteCount = Mathf.Min(symbols.Count, (list != null) ? list.Count : 0);
				for (int i = 0; i < overwriteCount; i++)
				{
					symbols[i].Overwrite(list[i]);
				}
			}
			else
			{
				// OFFLINE SHIM: no remote symbol table: keep the serialized inspector weights.
				OfflineBackend.Warn("SlotSymbolSettings", "using serialized symbol weights");
			}
			slotRandom = new SlotRandom(symbols.ConvertAll((SlotSymbol x) => x.weight).ToArray());
		}

		private void OnEnable()
		{
			PlayCount = PlayerPrefs.GetInt("SlotCount", 0);
		}

		public override void SetGrade(int grade)
		{
			// Grade navigation is a user-requested mode change, not another spin.
			// Refusing it while chance/jackpot state is active leaves both arrows
			// visibly clickable but inert until the whole tab is reopened. Retire all
			// transient spin state first, then rebuild the selected grade immediately.
			KillPendingAutoStops();
			for (int i = 0; state != 0; i++)
			{
				DoNext();
				if (i > 8)
				{
					break;
				}
			}
			state = 0;
			chanceCount = 0;
			jackpotCount = 0;
			waitUntilTime = Time.time;
			if (effectController != null) effectController.chanceRemainingChanged.Invoke(0);
			if (jingleAudio != null && jingleAudio.jingleSource != null) jingleAudio.jingleSource.Stop();
			machineGrade = grade;
			SetPayoutCells();
			bodyMaterialSetter.SetBodyMaterials(grade);
		}

		private void SetPayoutCells()
		{
			PayoutCell[] cells = LotteryView.Instance.cells;
			int cellIndex = 0;
			int symbolIndex = 0;
			while (cellIndex < cells.Length)
			{
				// v3.10 bug: symbolIndex is pre-incremented, so symbols[0] is never shown on the payout table.
				symbolIndex++;
				SlotSymbol slotSymbol = symbols[symbolIndex];
				Sprite sprite = slotSymbol.prefab.transform.GetChild(0).GetComponent<SpriteRenderer>().sprite;
				Texture texture;
				switch (slotSymbol.payoutType)
				{
				case LotteryPayoutType.Gold:
					texture = payout.gold;
					break;
				case LotteryPayoutType.Diamond:
					texture = payout.diamond;
					break;
				default:
					texture = payout.banana;
					break;
				}
				for (int i = 0; i != 2; i++)
				{
					float num = ((i != 0) ? slotSymbol.win2PayoutValue : slotSymbol.win3PayoutValue);
					if (num != 0f)
					{
						cells[cellIndex].SetCell(sprite, (i != 0) ? 2 : 3, texture, (PayoutMultiplier(machineGrade) * (double)num).ToString());
						cellIndex++;
					}
				}
				if (symbolIndex == 4)
				{
					break;
				}
			}
		}

		public override InfiniCoin GetLevelUpEfficiencyCost()
		{
			return new InfiniCoin();
		}

		public override InfiniCoin TryCost(int bet)
		{
			return Currency.Pow(10f, bet) * 5.0;
		}

		public InfiniCoin TryCost()
		{
			return TryCost(machineGrade);
		}

		public InfiniCoin PayoutMultiplier()
		{
			return PayoutMultiplier(machineGrade);
		}

		public InfiniCoin PayoutMultiplier(int bet)
		{
			return TryCost(bet) * (double)Mathf.Pow(payoutMultiplierBase, bet);
		}

		public override void Play()
		{
			if (Time.time > waitUntilTime && (!autoStop || state == 0))
			{
				waitUntilTime = Time.time + 0.1f;
				if (state == 0)
				{
					RequestSpin();
				}
				else DoNext();
			}
		}

		private void RequestSpin()
		{
			if (requestingSpin) return;
			requestingSpin = true;
			RankedApi.Instance.SpinSlot(machineGrade, OnSpinAuthorized);
		}

		private void OnSpinAuthorized(RankedApi.SlotSpinResponse reply, string requestError)
		{
			requestingSpin = false;
			if (!this) return;
			if (reply == null || !string.IsNullOrEmpty(requestError))
			{
				string message = string.IsNullOrEmpty(requestError) ? "Casino spin failed. Please try again." : requestError;
				Debug.LogWarning("Slot spin unavailable: " + message);
				PopupUI.ShowToast(message);
				waitUntilTime = Time.time + 0.5f;
				return;
			}
			for (int index = 0; index < reply.reels.Length; index++)
			{
				if (reply.reels[index] < 0 || reply.reels[index] >= symbols.Count)
				{
					Debug.LogWarning("Slot spin returned an invalid symbol");
					return;
				}
			}
			serverSpin = reply;
			slotRandom.result = new List<int>(reply.reels);
			state = 1;
			StartSpin();
			if (autoStop)
			{
				waitUntilTime = Time.time + 1.8f;
				KillPendingAutoStops();
				pendingAutoStops.Add(DOVirtual.DelayedCall(0.5f, DoNext));
				pendingAutoStops.Add(DOVirtual.DelayedCall(1f, DoNext));
				pendingAutoStops.Add(DOVirtual.DelayedCall(1.5f, DoNext));
			}
		}

		private void KillPendingAutoStops()
		{
			for (int i = 0; i < pendingAutoStops.Count; i++)
			{
				Tween tween = pendingAutoStops[i];
				if (tween != null && tween.IsActive())
				{
					tween.Kill();
				}
			}
			pendingAutoStops.Clear();
		}

		private void OnDisable()
		{
			KillPendingAutoStops();
		}

		public void DoNext()
		{
			if (state != 0)
			{
				// v3.10 bug: only emptiness is checked, so stopSound[state - 1] still overruns a 1- or 2-clip array.
				if (stopSound.Length != 0)
				{
					soundEffectSource.PlayOneShot(stopSound[state - 1]);
				}
				reelsController.StopSpin(state - 1);
				if (state == 2 && slotRandom.IsReach())
				{
					OnReach();
					if (jackpotCount <= 0)
					{
						jingleAudio.Reach();
					}
				}
				if (state == 3)
				{
					OnSpinEnd();
					if (jackpotCount <= 0)
					{
						jingleAudio.jingleSource.Stop();
					}
				}
				state = ((state == 3) ? 0 : (state + 1));
			}
			else RequestSpin();
		}

		public void StartChanceTime()
		{
			chanceCount = Random.Range(3, 12);
			effectController.chanceRemainingChanged.Invoke(chanceCount);
		}

		public void StartJackpot()
		{
			jackpotCount = Random.Range(3, 8);
			jingleAudio.StartJackpotJingle();
			effectController.onJackpot.Invoke();
		}

		private void OnReach()
		{
			effectController.onReach.Invoke();
		}

		public void OnSpinEnd()
		{
			effectController.onSpinEnd.Invoke();
			List<int> result = slotRandom.result;
			if (slotRandom.IsWin3())
			{
				effectController.onBigWin.Invoke();
				// v3.10 quirk: the jackpot test reads reel 0 but the payout is taken from reel 1.
				if (symbols[result[0]].payoutType == LotteryPayoutType.Jackpot)
				{
					StartJackpot(serverSpin != null ? serverSpin.jackpot_remaining : 0);
				}
				else ShowServerPayout();
				waitUntilTime = Time.time + 3f;
			}
			else if (slotRandom.IsWin2() && symbols[result[1]].win2PayoutValue > 0f)
			{
				effectController.onWin.Invoke();
				ShowServerPayout();
				waitUntilTime = Time.time + 1f;
			}
			FirebaseAnalyticsManager.Instance.PlayLotteryMachine("Slot", TryCost(machineGrade));
		}

		private void ShowServerPayout()
		{
			if (serverSpin?.payout == null || string.IsNullOrEmpty(serverSpin.payout_type)) return;
			payout.ShowServerPayout(serverSpin.payout_type,
				new InfiniCoin(serverSpin.payout.@base, serverSpin.payout.k_power));
		}

		public void StartSpin()
		{
			effectController.onSpinStart.Invoke();
			if (jackpotCount <= 0 && (bool)jingleAudio)
			{
				jingleAudio.StartJingle();
			}
			if (chanceCount >= 1)
			{
				effectController.chanceRemainingChanged.Invoke(chanceCount - 1);
				effectController.onWinNotice.Invoke();
			}
			else if (slotRandom.IsWinNotice())
			{
				effectController.onWinNotice.Invoke();
			}
			// v3.10 bug: both counters are decremented unconditionally every spin, so they run negative.
			chanceCount--;
			reelsController.StartSpin(slotRandom.result.ToArray());
			PlayCount++;
			PlayerPrefs.SetInt("SlotCount", PlayCount);
			if ((bool)resultPanel)
			{
				resultPanel.ClearResult();
			}
			payoutId = ((slotRandom.IsWin2() || slotRandom.IsWin3()) ? (slotRandom.result[1] * 2 + (slotRandom.IsWin3() ? 1 : 0)) : (-1));
		}

		private void StartJackpot(int remaining)
		{
			jackpotCount = Mathf.Max(0, remaining);
			jingleAudio.StartJackpotJingle();
			effectController.onJackpot.Invoke();
		}

		private void CalcResult()
		{
			if (jackpotCount >= 1)
			{
				do
				{
					slotRandom.Generate(1f, 0f);
				}
				while (slotRandom.result[0] == 0);
			}
			else
			{
				slotRandom.Generate();
			}
		}
	}
}
