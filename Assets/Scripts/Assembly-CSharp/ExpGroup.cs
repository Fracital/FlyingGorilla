using System;
using DG.Tweening;
using DG.Tweening.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ExpGroup : UIView
{
	public TextMeshProUGUI lvText;

	public TextMeshProUGUI expText;

	public Image fillImage;

	public void SetUi(int lv, int currentExp, int requireExp)
	{
		lvText.text = ((lv > 0) ? $"<size=80%>Lv</size>{lv}" : "");
		expText.text = $"{currentExp}/{requireExp}";
		fillImage.fillAmount = ToFillAmount(currentExp, requireExp);
	}

	// Unowned skins report a require of 0, and a raw divide there feeds NaN into the canvas.
	private static float ToFillAmount(int currentExp, int requireExp)
	{
		if (requireExp <= 0)
		{
			return 0f;
		}
		return Mathf.Clamp01((float)currentExp / (float)requireExp);
	}

	public void EarnExpAnimation(int lv, int previousExp, int newExp, int requireExp)
	{
		SetUi(lv, previousExp, requireExp);
		DOTween.To((DOSetter<float>)delegate(float v)
		{
			expText.text = $"{(int)Math.Round(v)}/{requireExp}";
		}, (float)previousExp, (float)newExp, 1f);
		fillImage.DOFillAmount(ToFillAmount(newExp, requireExp), 1f);
	}

	public void ShowExpAndHide(int lv, int previousExp, int newExp, int requireExp)
	{
		Show();
		SetUi(lv, previousExp, requireExp);
		DOVirtual.DelayedCall(0.2f, delegate
		{
			EarnExpAnimation(lv, previousExp, newExp, requireExp);
		});
		DOVirtual.DelayedCall(3f, Hide);
	}
}
