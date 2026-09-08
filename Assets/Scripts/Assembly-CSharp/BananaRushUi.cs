using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class BananaRushUi : MonoBehaviour
{
	public float previousPercent;

	public float currentPercent;

	public Image fillImage;

	public Text percentText;

	private void OnEnable()
	{
		currentPercent = BananaRushValue.Percent;
		if (previousPercent > currentPercent)
		{
			previousPercent = 0f;
		}
		fillImage.fillAmount = previousPercent * 0.01f;
		fillImage.DOFillAmount(currentPercent * 0.01f, 3f);
		float percent = previousPercent;
		DOTween.To(() => percent, delegate(float p)
		{
			percentText.text = string.Format("{0:F0}%", p);
		}, currentPercent, 3f);
		base.transform.DOShakeScale(1f, 0.05f, 10, 90f, fadeOut: false).SetLoops(3);
		previousPercent = currentPercent;
	}
}
