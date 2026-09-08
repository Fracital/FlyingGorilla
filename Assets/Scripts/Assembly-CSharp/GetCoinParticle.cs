using DG.Tweening;
using TMPro;
using UnityEngine;

public class GetCoinParticle : MonoBehaviour
{
	public TextMeshPro textMeshPro;

	public ParticleSystem particle;

	public void ShowParticle(string text)
	{
		Transform textTransform = textMeshPro.transform;
		textTransform.localPosition = Vector3.up * 0.8f;
		textTransform.DOLocalMoveY(textTransform.localPosition.y + 1f, 1f);
		textMeshPro.color = new Color(1f, 1f, 1f, 1f);
		textMeshPro.DOFade(0f, 1f);
		SetText(text);
		particle.Play();
	}

	private void SetText(string text)
	{
		textMeshPro.text = text;
	}
}
