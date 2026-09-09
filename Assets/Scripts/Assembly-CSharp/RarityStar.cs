using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class RarityStar : MonoBehaviour
{
	// Exactly zero scale collapses a UI rect to a degenerate AABB during canvas rebuild.
	private const float HiddenScale = 0.0001f;

	[SerializeField]
	private Image[] starImages;

	[SerializeField]
	private Transform[] backgrounds;

	public void SetStars(int count)
	{
		int filled = Mathf.Clamp(count, 0, starImages.Length);
		float backgroundScale = ((count <= 0) ? HiddenScale : 1f);
		for (int i = 0; i < starImages.Length; i++)
		{
			SetStarImage(starImages[i], i < filled, (float)i * 0.1f + 0.3f);
			if (i < backgrounds.Length)
			{
				backgrounds[i].DOComplete();
				backgrounds[i].localScale = Vector3.one * HiddenScale;
				backgrounds[i].DOScale(backgroundScale, 0.3f);
			}
		}
	}

	private void SetStarImage(Image star, bool isActive, float delay)
	{
		Transform transform = star.transform;
		transform.DOComplete();
		star.DOComplete();
		transform.localScale = Vector3.one * HiddenScale;
		transform.DOScale(isActive ? 1f : HiddenScale, 0.5f).SetDelay(delay);
		Color color = star.color;
		color.a = 0f;
		star.color = color;
		star.DOFade(isActive ? 1f : 0f, 0.5f).SetDelay(delay);
	}
}
