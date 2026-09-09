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
		// v3.10 bug: clamp ceiling is starImages.Length + 1, one past the last valid star index
		int num = Mathf.Clamp(count, 0, starImages.Length + 1);
		float num2 = ((count <= 0) ? 0f : 1f);
		for (int i = 0; i < starImages.Length; i++)
		{
			SetStarImage(starImages[i], i < num, (float)i * 0.1f + 0.3f);
			backgrounds[i].DOComplete();
			backgrounds[i].localScale = Vector3.one * HiddenScale;
			backgrounds[i].DOScale(num2, 0.3f);
		}
	}

	private void SetStarImage(Image star, bool isActive, float delay)
	{
		Transform transform = star.transform;
		transform.DOComplete();
		star.DOComplete();
		transform.localScale = Vector3.one * HiddenScale;
		float num = (isActive ? 1f : 0f);
		transform.DOScale(num, 0.5f).SetDelay(delay);
		Color color = star.color;
		color.a -= 1f;
		star.color = color;
		star.DOFade(num, 0.5f).SetDelay(delay);
	}
}
