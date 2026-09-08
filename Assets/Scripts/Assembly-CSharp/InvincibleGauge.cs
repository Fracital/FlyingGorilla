using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class InvincibleGauge : MonoBehaviour
{
	public List<Image> fillBars;

	public Material fullChargeMaterial;

	public Material defaultMaterial;

	private void OnEnable()
	{
		SetFill(0f);
	}

	public void SetFill(float value)
	{
		fillBars.ForEach(delegate(Image b)
		{
			b.fillAmount = value;
		});
	}

	public void FullFill(float time)
	{
		SetFill(1f);
		// OnComplete is attached per bar, so ResetFill runs once for every fill bar.
		fillBars.ForEach(delegate(Image b)
		{
			b.DOFillAmount(0f, time).SetEase(Ease.Linear).OnComplete(ResetFill);
		});
		fillBars.ForEach(delegate(Image b)
		{
			b.material = fullChargeMaterial;
		});
	}

	private void ResetFill()
	{
		SetFill(0f);
		fillBars.ForEach(delegate(Image b)
		{
			b.material = defaultMaterial;
		});
	}
}
