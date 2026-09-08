using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CardDescriptionPopup : MonoBehaviour
{
	public CardCatalogScriptableObject cardCatalogAsset;

	public static CardDescriptionPopup Instance;

	public Image background;

	public TextMeshProUGUI titleText;

	public TextMeshProUGUI descriptionText;

	public CardCell cardUi;

	public Button button;

	private UIView view;

	private CardData showingCard;

	private void Start()
	{
		Instance = this;
		view = GetComponent<UIView>();
	}

	public void Show(string cardId, string title = "")
	{
		// v3.10 bug: an unknown cardId yields null and SetPopupUi dereferences it.
		Show(cardCatalogAsset.cardCatalogAsset.Find((CardData x) => x.cardId == cardId), title);
	}

	public void Show(CardData card, string title = "")
	{
		showingCard = card;
		SetPopupUi(card, title);
		view.ShowFromBottom();
	}

	private void SetPopupUi(CardData card, string title = "")
	{
		CardCellColorSet cardCellColorSet = cardUi.cardCellAsset.cardCellDesigns[card.rank];
		background.color = cardCellColorSet.contentColor;
		if (card.isConsumable)
		{
			button.gameObject.SetActive(true);
			button.interactable = PlayFabInventory.GetItemCount(card.cardId) > 0;
		}
		else
		{
			button.gameObject.SetActive(false);
		}
		titleText.text = (string.IsNullOrEmpty(title) ? LocalizationSafe.Get(card.title) : title);
		descriptionText.text = LocalizationSafe.Get(card.description);
		cardUi.UpdateCardDesign(card);
		cardUi.UpdateItemCount();
	}

	public void ConsumeCard()
	{
		Inventory.ConsumeCard(showingCard);
		view.Hide();
	}
}
