using DG.Tweening;
using UnityEngine;

public class GamePlayView : UIView
{
	public CanvasGroup controlButton;

	public GameObject invincibleEffect;

	public InvincibleGauge invincibleGauge;

	public GamePlayScoreText gamePlayScoreText;

	private int _controlShowCount;

	private void ShowControlButton()
	{
		controlButton.gameObject.SetActive(true);
		controlButton.alpha = 1f;
		controlButton.DOFade(0f, 6f).OnComplete(delegate
		{
			controlButton.gameObject.SetActive(false);
		});
	}

	private void Start()
	{
		controlButton.alpha = 0f;
		controlButton.gameObject.SetActive(false);
		_controlShowCount = PlayerPrefs.GetInt("ControlShowCount");
		if (_controlShowCount > 10)
		{
			return;
		}
		GameController.OnGameStateChanged.AddListener(delegate(MainState state)
		{
			if (state == MainState.InGame && Settings.TapToMove && _controlShowCount <= 10)
			{
				_controlShowCount++;
				ShowControlButton();
				PlayerPrefs.SetInt("ControlShowCount", _controlShowCount);
			}
		});
	}

	public void SetInvincibleEffectActive(bool isActive)
	{
		invincibleEffect.SetActive(isActive);
	}
}
