using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "CardCatalog", menuName = "pinbit/CardCatalogAsset", order = 1)]
public class CardCatalogScriptableObject : ScriptableObject
{
	[FormerlySerializedAs("cardCellDesigns")]
	public List<CardData> cardCatalogAsset;
}
