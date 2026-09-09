using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CardDescriptionPopup : MonoBehaviour
{
	public CardCatalogScriptableObject cardCatalogAsset;

	private static CardDescriptionPopup _instance;

	// UIView.Awake deactivates hideOnAwake views, so neither Awake nor Start runs
	// on this popup until it is first shown; resolve it lazily including inactive objects.
	public static CardDescriptionPopup Instance
	{
		get
		{
			if (!_instance)
			{
				_instance = Object.FindAnyObjectByType<CardDescriptionPopup>(FindObjectsInactive.Include);
			}
			return _instance;
		}
		set
		{
			_instance = value;
		}
	}

	public Image background;

	public TextMeshProUGUI titleText;

	public TextMeshProUGUI descriptionText;

	public CardCell cardUi;

	public Button button;

	private UIView view;

	private CardData showingCard;

	private void Awake()
	{
		_instance = this;
	}

	private void Start()
	{
		_instance = this;
		view = GetComponent<UIView>();
	}

	private UIView View => view ? view : (view = GetComponent<UIView>());

	public void Show(string cardId, string title = "")
	{
		CardData card = cardCatalogAsset.cardCatalogAsset.Find((CardData x) => x.cardId == cardId);
		if (card == null)
		{
			Debug.LogWarning($"CardDescriptionPopup: no catalog entry for card id '{cardId}'");
			return;
		}
		Show(card, title);
	}

	public void Show(CardData card, string title = "")
	{
		if (card == null)
		{
			return;
		}
		showingCard = card;
		SetPopupUi(card, title);
		View.ShowFromBottom();
	}

	private void SetPopupUi(CardData card, string title = "")
	{
		CardCellColorSet[] designs = cardUi.cardCellAsset.cardCellDesigns;
		CardCellColorSet cardCellColorSet = designs[Mathf.Clamp(card.rank, 0, designs.Length - 1)];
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
		View.Hide();
	}
}
