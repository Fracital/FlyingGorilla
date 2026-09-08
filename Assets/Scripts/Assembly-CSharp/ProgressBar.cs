using UnityEngine;
using UnityEngine.UI;

public class ProgressBar : MonoBehaviour
{
	private GameObject _player;

	public Text startLevelText;

	public Text goalLevelText;

	public Image progressImage;

	private float _stageDistance;

	private float _startPosition;

	public static float progress;

	public void SetProgressBar(int level)
	{
		startLevelText.text = (level - 1).ToString();
		goalLevelText.text = level.ToString();
		progress = 0f;
		progressImage.fillAmount = 0f;
		// v3.10 uses the UnityEngine.Object implicit bool conversion here, not op_Inequality.
			if (ChunkController.Instance)
		{
			_stageDistance = ChunkController.Instance.startObstacleInterval * (float)ChunkController.Instance.levelLength + ChunkController.Instance.startDelayChunkDistance;
		}
		_player = PlayerController.OfThisScene.gameObject;
		_startPosition = CameraController.Instance.transform.position.z;
	}

	private void Start()
	{
		GamePlayManager.OnGameStart.AddListener(delegate(int lv)
		{
			// v3.10 bug: the event argument lv is ignored and the static StageLevel is read instead.
			gameObject.SetActive(GamePlayManager.StageLevel > 0);
			SetProgressBar(GamePlayManager.StageLevel);
		});
		SetProgressBar(GamePlayManager.StageLevel);
		gameObject.SetActive(GamePlayManager.StageLevel > 0);
	}

	private void Update()
	{
		if (GamePlayManager.CurrentState == GameState.PlayingLevelMode)
		{
			progress = (_player.transform.position.z + 1E-07f - _startPosition) / _stageDistance;
			progressImage.fillAmount = progress;
		}
	}
}
