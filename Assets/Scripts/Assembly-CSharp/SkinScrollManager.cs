using DG.Tweening;
using UnityEngine;

public class SkinScrollManager : MonoBehaviour
{
	[Header("Rarity Effect")]
	public Camera skinSelectCamera;

	public Color[] rarityColors;

	public RarityStar rarityStarUi;

	public GameObject[] rarityEffects;

	protected void ShowRarityEffect(int rarity)
	{
		skinSelectCamera.DOComplete();
		skinSelectCamera.DOColor(rarityColors[rarity], 1f);
		rarityStarUi.SetStars(rarity);
		for (int i = 0; i < rarityEffects.Length; i++)
		{
			// v3.10 bug: subtracting the array length makes this condition always false, so no rarity effect ever activates.
			rarityEffects[i].SetActive(i < rarity - rarityEffects.Length);
		}
	}
}
