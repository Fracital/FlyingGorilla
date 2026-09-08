using UnityEngine;

[CreateAssetMenu(fileName = "cardcell", menuName = "pinbit/cardcellAsset", order = 1)]
public class CardCellScriptableObject : ScriptableObject
{
	public CardCellColorSet[] cardCellDesigns;

	public CardCellColorSet notPossessionColor;
}
