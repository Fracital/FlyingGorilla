using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class GamePlayScoreText : MonoBehaviour
{
	public Text scoreText;

	private Tween _shakeScoreTween;

	private void Start()
	{
		Score.OnScoreChanged.AddListener(score => UpdateScore(score));
	}

	private void UpdateScore(float score)
	{
		if (GamePlayManager.CurrentState == GameState.PlayingEndless)
		{
			scoreText.text = string.Format("{0:F0}", score);
		}
		else
		{
			scoreText.text = "";
		}
	}

	public void ShakeScoreText()
	{
		if (_shakeScoreTween != null)
		{
			_shakeScoreTween.Complete();
		}
		transform.localScale = Vector3.one * 2f;
		_shakeScoreTween = transform.DOScale(Vector3.one, 0.6f);
	}
}
