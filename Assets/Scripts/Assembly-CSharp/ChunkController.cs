using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Serialization;

public class ChunkController : MonoBehaviour
{
	public static ChunkController Instance;

	[FormerlySerializedAs("GameMode")]
	public GameMode stageMode;

	private ChunkBackground[] _chunkBackgrounds;

	public int backgroundLength;

	public int obstacleLength = 8;

	public StagePartsAsset stagePartsAsset;

	public Material riverMaterial;

	public Color[] riverColors;

	public float startDelayChunkDistance = 40f;

	public int levelLength = 30;

	[FormerlySerializedAs("obstacleInterval")]
	public float startObstacleInterval = 14f;

	private float _backgroundHeadPosition;

	private float _obstacleHeadPosition;

	private int _useMaxSeedParts;

	private Transform[] _chunkObstacles;

	private List<Queue<GameObject>> chunkObstaclePool;

	private int _stageLevel = 1;

	private int _obstacleProgress;

	private int _backgroundProgress;

	private int _chunkBackgroundNum;

	private Vector3 GetObstacleHeadPosition => Vector3.forward * _obstacleHeadPosition;

	private Vector3 GetBackgroundHeadPosition()
	{
		return Vector3.forward * _backgroundHeadPosition;
	}

	private int clamp01(int num)
	{
		return Mathf.Clamp(num, 0, 1);
	}

	public void Initialize(int stage)
	{
		_stageLevel = stage;
		if (stageMode == GameMode.SeedStage)
		{
			Random.InitState(stage);
			_stageLevel = GamePlayManager.StageLevel;
			int partsLength = stagePartsAsset.seedStageRandomPartPrefabs.Length;
			float ratio = Mathf.Clamp01((float)_stageLevel / 36f);
			_useMaxSeedParts = Mathf.Clamp(Mathf.FloorToInt(ratio * ((float)(partsLength + 1) - 4f) + 4f), 0, partsLength - 1);
		}
		else
		{
			Random.InitState((int)System.DateTime.Now.Ticks);
		}
		Instance = this;
		_chunkBackgroundNum = Random.Range(0, stagePartsAsset.stageBackgrounds.Length);
		if (stage == -1)
		{
			startObstacleInterval = 14f;
		}
		else if (stage == 0)
		{
			// OFFLINE SHIM: v3.10 read this unguarded.
			startObstacleInterval = (float)OfflineBackend.GetDouble("EndlessModeObstacleInterval", 14.0);
		}
		else
		{
			// OFFLINE SHIM: v3.10 read this unguarded.
			startObstacleInterval = (float)OfflineBackend.GetDouble("LevelModeObstacleInterval", 14.0);
		}
		InitializeChunks();
	}

	private void InitializeChunks()
	{
		base.enabled = true;
		_obstacleHeadPosition = CameraController.Instance.transform.position.z + startDelayChunkDistance;
		riverMaterial.DOColor(riverColors[Random.Range(0, riverColors.Length)], "_Color", 3f);
		if (_stageLevel >= 1)
		{
			levelLength = Mathf.FloorToInt(Mathf.Clamp01((float)_stageLevel * 0.05f) * 24f + 6f);
		}
		else if (_stageLevel == -1)
		{
			levelLength = Random.Range(1, 6);
		}
		backgroundLength = 86 / (int)stagePartsAsset.stageBackgrounds[_chunkBackgroundNum].GetComponent<ChunkBackground>().chunkSize + 2;
		if (_chunkBackgrounds == null)
		{
			_chunkBackgrounds = new ChunkBackground[backgroundLength];
		}
		if (_chunkObstacles == null)
		{
			_chunkObstacles = new Transform[obstacleLength];
		}
		_obstacleProgress = 0;
		for (int i = 0; i < _chunkBackgrounds.Length; i++)
		{
			if (!_chunkBackgrounds[i])
			{
				UpdateChunkBackground(i);
			}
		}
		for (int j = 0; j < _chunkObstacles.Length; j++)
		{
			if ((bool)_chunkObstacles[j])
			{
				Object.Destroy(_chunkObstacles[j].gameObject);
			}
			_chunkObstacles[j] = new GameObject().transform;
			_chunkObstacles[j].parent = transform;
		}
	}

	private void Update()
	{
		if (GamePlayManager.CurrentState == GameState.GameOver || GamePlayManager.CurrentState == GameState.LevelClear)
		{
			base.enabled = false;
			return;
		}
		float playerZ = PlayerController.OfThisScene.transform.position.z;
		if (_backgroundHeadPosition - _chunkBackgrounds[0].chunkSize * (float)backgroundLength + 10f < playerZ)
		{
			UpdateChunkBackground(_backgroundProgress % backgroundLength);
		}
		if (_chunkObstacles.Length != 0 && _obstacleHeadPosition - playerZ < startObstacleInterval * 7f)
		{
			UpdateChunkObstacle(_obstacleProgress % _chunkObstacles.Length);
		}
	}

	private void UpdateChunkObstacle(int targetChunk)
	{
		if (stageMode == GameMode.Endless)
		{
			GameObject[] endlessParts = stagePartsAsset.endlessStagePartPrefabs;
			ChangeAndRepositionObstacle(targetChunk, endlessParts[Random.Range(0, endlessParts.Length)]);
		}
		if (stageMode == GameMode.SeedStage)
		{
			if (_obstacleProgress < levelLength)
			{
				int pick = Random.Range(0, _useMaxSeedParts + 1);
				GameObject[] seedParts = stagePartsAsset.seedStageRandomPartPrefabs;
				// v3.10 bug: clamp upper bound is Length instead of Length - 1, so a maxed pick indexes out of range.
				ChangeAndRepositionObstacle(targetChunk, seedParts[Mathf.Clamp(pick, 0, seedParts.Length - 1)]);
			}
			else if (_obstacleProgress == levelLength)
			{
				ChangeAndRepositionObstacle(targetChunk, stagePartsAsset.goalChunk);
			}
			else
			{
				ChangeAndRepositionObstacle(targetChunk, stagePartsAsset.nullChunk);
			}
		}
		_obstacleProgress++;
	}

	private void ChangeAndRepositionObstacle(int targetChunk, GameObject obj)
	{
		Object.Destroy(_chunkObstacles[targetChunk].gameObject);
		_chunkObstacles[targetChunk] = Object.Instantiate(obj, transform).transform;
		_chunkObstacles[targetChunk].transform.position = GetObstacleHeadPosition;
		_obstacleHeadPosition += startObstacleInterval * Mathf.Clamp(PlayerController.Speed / 50f, 1f, 10f);
	}

	private void UpdateChunkBackground(int target)
	{
		if ((bool)_chunkBackgrounds[target])
		{
			_chunkBackgrounds[target].transform.position = GetBackgroundHeadPosition();
		}
		else
		{
			// Low graphics settings swap every chunk for the cheap background.
			GameObject prefab = ((Settings.graphicValue < 1) ? stagePartsAsset.badBackground : stagePartsAsset.stageBackgrounds[_chunkBackgroundNum]);
			_chunkBackgrounds[target] = Object.Instantiate(prefab, GetBackgroundHeadPosition(), Quaternion.identity, transform).GetComponent<ChunkBackground>();
		}
		_backgroundHeadPosition += _chunkBackgrounds[target].chunkSize;
		_backgroundProgress++;
	}

	public float GetGoalPosition()
	{
		return startObstacleInterval * (float)levelLength + startDelayChunkDistance;
	}
}
