using Firebase.RemoteConfig;
using UnityEngine;
using UnityEngine.Serialization;

public class PlayerController : MonoBehaviour
{
	public static PlayerController OfThisScene;

	public Rigidbody rb;

	public static float Speed = 30f;

	public float startSpeed = 30f;

	public float speedCoeficient = 0.8f;

	public float maxSpeed = 68f;

	public Material invincibleMaterial;

	public bool isMove;

	public ParticleSystem invincibleParticle;

	[FormerlySerializedAs("gorillaRagdoll")]
	public GorillaRagdoll gorillaRagdollPrefab;

	public GorillaRagdoll ragdoll;

	private ParticleSystem _speedParticle;

	private bool _stop;
	private bool physicsPaused;
	private bool resumeKinematic;

	private float _currentPos;

	private float _targetPos;

	private float _baseMousePositionX;

	private float _ksk;

	// Simulation runs on its own fixed clock; rendering extrapolates from it.
	private float _simZ;
	private float _accumulator;
	private bool _simStarted;
	private bool _clearCoast;
	private float _clearFlySpeed;

	// Cap catch-up work so a long frame hitch cannot stall the main thread.
	private const int MaxCatchUpSteps = 8;

	private RigidbodyConstraints _startRbConstraints;

	private float _startPosition;

	private PlayerCollision _playerCollision;

	private GorillaSkinSetter _skinSetter;

	private Color _fogColor;

	private Quaternion _startLightRotation;

	private InvincibleManager invincibleManager;

	private static float[] _levelModeStartSpeed;

	private static float _endlessModeStartSpeed = 25f;

	private static float _endlessModeSpeedUp = 0.8f;

	private void Awake()
	{
		OfThisScene = this;
		_playerCollision = GetComponent<PlayerCollision>();
		_skinSetter = GetComponent<GorillaSkinSetter>();
		GamePlayManager.OnGameOver.AddListener(GameOver);
	}

	private void Start()
	{
		ApplyRemoteConfig();
		_currentPos = 0f;
		_speedParticle = CameraController.Instance.speedParticle;
		_startRbConstraints = rb.constraints;
		_startPosition = transform.position.z;
		invincibleManager = new InvincibleManager((GamePlayManager.StageLevel != 0) ? 10f : 20f, this);
	}

	private void OnDisable()
	{
		GamePlayManager.OnGameOver.RemoveListener(GameOver);
		invincibleManager.ForceFinishInvincible();
	}

	private void ApplyRemoteConfig()
	{
		_levelModeStartSpeed = new float[6];
		for (int i = 0; i < 5; i++)
		{
			// OFFLINE SHIM: v3.10 read this unguarded.
			_levelModeStartSpeed[i] = (float)OfflineBackend.GetDouble(string.Format("LevelModeSpeed{0}", i * 10), 25.0);
		}
		// OFFLINE SHIM: v3.10 read this unguarded.
		_levelModeStartSpeed[5] = (float)OfflineBackend.GetDouble("LevelModeSpeed50", 60.0);
		// OFFLINE SHIM: v3.10 read this unguarded.
		_endlessModeStartSpeed = (float)OfflineBackend.GetDouble("EndlessModeStartSpeed", 25.0);
		// v3.10 bug PRESERVED: the binary reads "EndlessModeSpeedUp" while RemoteConfigManager
		// registers only "EndlessModeStartSpeedUp" (both literals verified distinct in metadata).
		// The wrong key is kept deliberately; only the crash on an unset key is handled.
		// OFFLINE SHIM: v3.10 threw FormatException here whenever the fetch failed.
		_endlessModeSpeedUp = (float)OfflineBackend.GetDouble("EndlessModeSpeedUp", 0.8);
	}

	public void Restart()
	{
		rb.isKinematic = false;
		rb.useGravity = false;
		rb.linearVelocity = Vector3.zero;
		rb.angularVelocity = Vector3.zero;
		resumeKinematic = false;
		if (physicsPaused) rb.isKinematic = true;
		// GamePlayManager.Start can call this before this component's own Start runs.
		if (invincibleManager != null) invincibleManager.ForceFinishInvincible();
		if (CameraController.Instance != null)
		{
			// The camera stops at the goal on clear and only moves forward; without
			// rewinding it here _simZ starts at the previous level's goal and every
			// segment mismatches the server replay.
			CameraController.Instance.ResetToStart();
			transform.position = new Vector3(0f, 1f, CameraController.Instance.transform.position.z - 6f);
			CameraController.Instance.CameraMoveStart();
		}
		_startPosition = transform.position.z;
		_simZ = transform.position.z;
		_accumulator = 0f;
		_simStarted = false;
		_clearCoast = false;
	}

	public void SetPlayerInitialSpeed(int stageLevel)
	{
		rb.position = new Vector3(0f, 1f, CameraController.Instance.transform.position.z - 3f);
		if (stageLevel == -1)
		{
			startSpeed = 40f;
			// Banana rush zeroes the coefficient; CalcPlayerSpeed ignores it off endless mode.
			speedCoeficient = 0f;
		}
		else if (stageLevel == 0)
		{
			startSpeed = _endlessModeStartSpeed;
			speedCoeficient = _endlessModeSpeedUp;
		}
		else if (stageLevel >= 1)
		{
			int i = stageLevel / 10;
			int last = _levelModeStartSpeed.Length - 1;
			float a = _levelModeStartSpeed[Mathf.Clamp(i, 0, last)];
			float b = _levelModeStartSpeed[Mathf.Clamp(i + 1, 0, last)];
			startSpeed = Mathf.Lerp(a, b, Mathf.Clamp((float)(stageLevel % 10) * 0.1f, 0f, 1f));
		}
	}

	private void Update()
	{
		if (_stop || GamePlayManager.CurrentState == GameState.Prepare)
		{
			return;
		}
		bool playing = GamePlayManager.CurrentState == GameState.PlayingLevelMode || GamePlayManager.CurrentState == GameState.PlayingEndless;
		if (playing)
		{
			if (!_simStarted)
			{
				_simZ = rb.position.z;
				_accumulator = 0f;
				_simStarted = true;
			}
			float step = 1f / (float)GorillaEye.TickRate;
			_accumulator += Time.deltaTime;
			int steps = 0;
			while (_accumulator >= step && steps < MaxCatchUpSteps)
			{
				SimulationStep(step, PlayerInput.InputX);
				_accumulator -= step;
				steps++;
			}
			if (steps >= MaxCatchUpSteps)
			{
				_accumulator = 0f;
			}
			AudioManager.SetPitch((Speed - 20f) * 0.033333f + 0.5f);
			ParticleSystem.EmissionModule emission = _speedParticle.emission;
			emission.rateOverTime = Mathf.Clamp((Speed - 35f) * 2f, 0f, 30f);
		}
		else if (GamePlayManager.CurrentState == GameState.LevelClear)
		{
			// Cosmetic coast straight out past the stopped camera; the validated trace is
			// already flushed, so this records no ticks and earns no score.
			if (!_clearCoast)
			{
				_clearCoast = true;
				_accumulator = 0f;
				_clearFlySpeed = Mathf.Max(Speed, 20f);
				if (rb != null)
				{
					if (!rb.isKinematic)
					{
						rb.linearVelocity = Vector3.zero;
						rb.angularVelocity = Vector3.zero;
					}
					rb.isKinematic = true;
					rb.useGravity = false;
				}
			}
			Vector3 flyPosition = transform.position;
			flyPosition.z += _clearFlySpeed * Time.deltaTime;
			transform.SetPositionAndRotation(flyPosition, Quaternion.Euler(0f, 0f, _currentPos * 75f * 0.5f));
			_simZ = flyPosition.z;
			return;
		}
		else
		{
			_simZ = rb.position.z;
			_accumulator = 0f;
		}
		float wave = Mathf.Cos(Time.time * Mathf.PI * 3f);
		float renderPos = _currentPos;
		if (playing)
		{
			float renderTarget = PlayerInput.InputX * 2f;
			float lateralRate = Mathf.Clamp(ChunkController.Instance.startObstacleInterval * Speed / 14f, 25f, 50f) * 0.7f;
			renderPos = Mathf.MoveTowards(_currentPos, renderTarget, lateralRate * _accumulator);
		}
		Quaternion rotation = Quaternion.Euler(0f, 0f, renderPos * 75f * 0.5f) * Quaternion.AngleAxis(wave * 0.4f, transform.right);
		float z = _simZ + ChunkController.Instance.startObstacleInterval * (Speed * _accumulator) / 14f;
		transform.SetPositionAndRotation(new Vector3(renderPos, 1f, z), rotation);
	}

	// One authoritative tick. Server replay in internal/sim/sim.go mirrors this exactly.
	public void SimulationStep(float dt, float inputX)
	{
		_targetPos = inputX * 2f;
		MoveLeftRight(dt);
		Speed = CalcPlayerSpeed();
		Score.Earn(dt * Speed * 0.1f);
		_simZ += ChunkController.Instance.startObstacleInterval * (Speed * dt) / 14f;
		GorillaEye.Record(inputX, _currentPos, _simZ, Speed, Score.GetScore(), IsInvincible());
		// The goal trigger fires off the extrapolated render position, which is ahead
		// of _simZ; the server only sees whole ticks and would reject the clear.
		if (GorillaEye.Active && ChunkController.Instance.stageMode == GameMode.SeedStage &&
			_simZ >= ChunkController.Instance.GetGoalPosition())
		{
			GamePlayManager.Instance.StageClear();
		}
	}

	public float SimZ => _simZ;

	public float SimX => _currentPos;

	private void MoveLeftRight(float dt)
	{
		float rate = Mathf.Clamp(ChunkController.Instance.startObstacleInterval * Speed / 14f, 25f, 50f);
		if (_currentPos > _targetPos)
		{
			_currentPos += rate * dt * -0.7f;
			if (_currentPos < _targetPos)
			{
				_currentPos = _targetPos;
			}
		}
		else if (_currentPos < _targetPos)
		{
			_currentPos += rate * dt * 0.7f;
			if (_currentPos > _targetPos)
			{
				_currentPos = _targetPos;
			}
		}
	}

	private float CalcPlayerSpeed()
	{
		if (GamePlayManager.StageLevel != 0)
		{
			return Mathf.Clamp(startSpeed, 0f, 50f);
		}
		return Mathf.Clamp(_ksk + Mathf.Sqrt(_simZ * speedCoeficient + startSpeed * startSpeed), 0f, maxSpeed);
	}

	public void Accelerate(float a)
	{
		_ksk += a;
	}

	public void GameOver()
	{
		Debug.Log("GameOver");
		_stop = true;
		ParticleSystem.EmissionModule emission = _speedParticle.emission;
		emission.rateOverTime = 0f;
		if (GorillaSkinManager.SelectedCharacterId < 0)
		{
			rb.isKinematic = false;
			rb.useGravity = true;
			rb.constraints = RigidbodyConstraints.None;
			rb.linearVelocity = Vector3.forward * Speed;
			return;
		}
		InstantiateGorillaRagdoll();
		for (int i = 0; i < transform.childCount; i++)
		{
			transform.GetChild(i).gameObject.SetActive(false);
		}
	}

	private void InstantiateGorillaRagdoll()
	{
		ragdoll = Object.Instantiate(gorillaRagdollPrefab, transform.position, transform.rotation);
		ragdoll.SetVelocity(Vector3.forward * Speed);
	}

	public void ChargeInvincibleEnergy(float value = 1f)
	{
		invincibleManager.Charge(value);
	}

	public void SetInvincible(bool isInvincible)
	{
		_playerCollision.SetInvincible(isInvincible);
	}

	public bool IsInvincible()
	{
		return _playerCollision.IsInvincible();
	}

	public void SetInvincibleEffectActive(bool isActive)
	{
		UIManager.Instance.gamePlayView.invincibleEffect.SetActive(isActive);
		if (isActive)
		{
			invincibleParticle.Play();
			ChangeSkinToInvincible();
			AudioManager.PlayInvincibleBgm();
		}
		else
		{
			invincibleParticle.Stop();
			_skinSetter.RevertMaterial();
			AudioManager.RevertBgm();
		}
	}

	public void ChangeSkinToInvincible()
	{
		_skinSetter.ChangeMaterialTemporarily(invincibleMaterial);
	}

	public void RevertSkin()
	{
		_skinSetter.RevertMaterial();
	}

	public void Pause()
	{
		_stop = true;
		if (!rb) return;
		if (!physicsPaused) resumeKinematic = rb.isKinematic;
		physicsPaused = true;
		if (!rb.isKinematic)
		{
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
		}
		rb.isKinematic = true;
	}

	public void Resume()
	{
		if (GamePlayManager.CurrentState != GameState.PlayingLevelMode && GamePlayManager.CurrentState != GameState.PlayingEndless) return;
		if (physicsPaused && rb) rb.isKinematic = resumeKinematic;
		physicsPaused = false;
		_stop = false;
	}
}
