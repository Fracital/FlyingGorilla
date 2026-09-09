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
		if (rarityColors.Length > 0)
		{
			skinSelectCamera.DOColor(rarityColors[Mathf.Clamp(rarity, 0, rarityColors.Length - 1)], 1f);
		}
		rarityStarUi.SetStars(rarity);
		for (int i = 0; i < rarityEffects.Length; i++)
		{
			rarityEffects[i].SetActive(i < rarity);
		}
	}
}
