using UnityEngine;

public class CardCellSetter : MonoBehaviour
{
	public CardCatalogScriptableObject cardAssets;

	public string cardId;

	private CardCell cell;

	private void Start()
	{
		cell = GetComponent<CardCell>();
		cell.UpdateCardDesign(cardAssets.cardCatalogAsset.Find((CardData x) => x.cardId == cardId));
	}

	private void Update()
	{
	}
}
