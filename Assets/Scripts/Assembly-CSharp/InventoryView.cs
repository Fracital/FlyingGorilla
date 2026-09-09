using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class InventoryView : MonoBehaviour
{
	public CardCatalogScriptableObject cardCatalogAsset;

	public Transform contentTransform;

	public GridLayoutGroup gridLayout;

	private List<CardCell> cardCellList = new List<CardCell>();

	[SerializeField]
	private CardCell cardCellPrefab;

	private void Start()
	{
		CreateCards(cardCatalogAsset.cardCatalogAsset);
		PlayFabInventory.OnInventoryUpdated.AddListener(UpdateInventory);
	}

	private void UpdateInventory()
	{
		foreach (CardCell cardCell in cardCellList)
		{
			cardCell.UpdateItemCount();
		}
	}

	public void CreateCards(List<CardData> cardData)
	{
		foreach (CardData datum in cardData)
		{
			if (datum.rank == 0)
			{
				int spacerCount = 0;
				while ((spacerCount + cardCellList.Count) % 3 != 0)
				{
					// Must be a RectTransform from creation; a plain Transform under a Canvas makes layout emit "Invalid AABB".
					new GameObject("Spacer", typeof(RectTransform)).transform.SetParent(contentTransform, false);
					spacerCount++;
				}
			}
			CardCell cardCell = Object.Instantiate(cardCellPrefab, contentTransform);
			cardCell.Initialize(datum);
			cardCellList.Add(cardCell);
		}
	}
}
