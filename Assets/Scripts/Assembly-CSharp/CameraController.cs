using DG.Tweening;
using UnityEngine;

public class CameraController : MonoBehaviour
{
	public static CameraController Instance;

	private GameObject _player;

	public ParticleSystem speedParticle;

	public GameObject confettiPrefab;

	private Vector3 _diffPos = new Vector3(0f, 2.4f, -2.55f);

	private Vector3 startEuler;

	private Transform _thisTransform;

	private bool stopCamera;

	private Tween _cameraTween;

	private float _startZ;

	private void Awake()
	{
		Instance = this;
		_startZ = transform.position.z;
	}

	// The camera only moves forward, so a new level must rewind it or its chunks
	// spawn past the previous level's end.
	public void ResetToStart()
	{
		Vector3 position = transform.position;
		transform.position = new Vector3(position.x, position.y, _startZ);
		stopCamera = false;
	}

	private void Start()
	{
		_player = PlayerController.OfThisScene.gameObject;
		_thisTransform = transform;
		startEuler = _thisTransform.eulerAngles;
		stopCamera = false;
	}

	private void OnEnable()
	{
		GamePlayManager.OnGameOver.AddListener(OnGameOver);
		GamePlayManager.OnLevelCleared.AddListener(ShowConfettiEffect);
	}

	private void OnDisable()
	{
		GamePlayManager.OnGameOver.RemoveListener(OnGameOver);
		GamePlayManager.OnLevelCleared.RemoveListener(ShowConfettiEffect);
	}

	private void OnGameOver()
	{
		stopCamera = true;
	}

	public void CameraMoveStart()
	{
		stopCamera = false;
	}

	private void ShowConfettiEffect(int lv = 0)
	{
		Object.Destroy(Object.Instantiate(confettiPrefab, transform), 4f);
		stopCamera = true;
	}

	private void LateUpdate()
	{
		if (stopCamera)
		{
			return;
		}
		Vector3 playerPos = _player.transform.position;
		// Forward-only: the camera never tracks backwards past its current z.
		if (playerPos.z + _diffPos.z > _thisTransform.position.z)
		{
			_thisTransform.position = new Vector3(playerPos.x * 0.6f, playerPos.y + _diffPos.y, playerPos.z + _diffPos.z);
		}
		_thisTransform.rotation = Quaternion.Euler(startEuler.x, startEuler.y, _thisTransform.position.x * 0.8f + startEuler.z);
	}
}
