using DG.Tweening;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class ReelBackgroundEffect : MonoBehaviour, IEffectReceiver
	{
		private Tween tween;

		[ColorUsage(false, true)]
		public Color onColor;

		[ColorUsage(false, true)]
		public Color offColor;

		private Material backgroundMaterial;

		private void Start()
		{
			backgroundMaterial = GetComponent<Renderer>().material;
			backgroundMaterial.EnableKeyword("_EMISSION");
		}

		private void SetColor(Color color)
		{
			backgroundMaterial.SetColor("_EmissionColor", color);
		}

		public void SpinStart()
		{
			tween.Kill();
			SetColor(offColor);
		}

		public void WinNotice()
		{
			tween.Kill();
			tween = backgroundMaterial.DOColor(offColor, "_EmissionColor", 0.21f).ChangeStartValue(onColor).SetLoops(3);
		}

		public void Reach()
		{
			SetColor((onColor + offColor) * 0.5f);
		}

		public void SpinEnd()
		{
			tween.Kill();
			SetColor(offColor);
		}

		public void Win()
		{
			tween.Kill();
			tween = backgroundMaterial.DOColor(offColor, "_EmissionColor", 1f).ChangeStartValue(onColor);
		}

		public void BigWin()
		{
			tween.Kill();
			tween = backgroundMaterial.DOColor(offColor, "_EmissionColor", 0.1f).ChangeStartValue(onColor).SetLoops(-1, LoopType.Yoyo);
		}

		public void Lose()
		{
		}
	}
}
