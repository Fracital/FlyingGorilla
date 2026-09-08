using Gamestrap;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CardCell : MonoBehaviour
{
	public CardCellScriptableObject cardCellAsset;

	public TextMeshProUGUI titleText;

	public Image iconImage;

	public TextMeshProUGUI valueText;

	public Image frameImage;

	public Image contentImage;

	public GradientEffect backgroundGradient;

	public Shadow shadow;

	private CardData cardData;

	public void Initialize(CardData data)
	{
		UpdateCardDesign(data);
		UpdateItemCount();
		GetComponent<Button>().enabled = cardData.cardId.Length > 0;
	}

	public void UpdateCardDesign(CardData data)
	{
		cardData = data;
		titleText.text = LocalizationSafe.Get(data.typeText);
		iconImage.sprite = data.iconImage;
	}

	public void UpdateItemCount()
	{
		valueText.text = cardData.valueText + "\n" + Inventory.GetCardCountText(cardData.cardId);
		UpdateColors();
	}

	private void UpdateColors()
	{
		// v3.10 bug: Clamp upper bound is Length instead of Length - 1, so rank == Length throws IndexOutOfRangeException.
		CardCellColorSet cardCellColorSet = ((cardData.cardId != "" && Inventory.GetCardCount(cardData.cardId) == 0) ? cardCellAsset.notPossessionColor : cardCellAsset.cardCellDesigns[Mathf.Clamp(cardData.rank, 0, cardCellAsset.cardCellDesigns.Length)]);
		frameImage.color = cardCellColorSet.frameColor;
		contentImage.color = cardCellColorSet.contentColor;
		backgroundGradient.top = cardCellColorSet.iconBackground.colorKeys[0].color;
		backgroundGradient.bottom = cardCellColorSet.iconBackground.colorKeys[1].color;
		shadow.effectColor = cardCellColorSet.contentColor;
	}

	public void ShowCardDescriptionPopup()
	{
		CardDescriptionPopup.Instance.Show(cardData, "");
	}
}
