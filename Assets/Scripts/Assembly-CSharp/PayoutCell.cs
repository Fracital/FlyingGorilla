using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PayoutCell : MonoBehaviour
{
	public Image[] symbols;

	public RawImage payoutImage;

	public TextMeshProUGUI payoutText;

	public void SetCell(Sprite symbol, int lineCount, Texture payoutSprite, string payoutText)
	{
		for (int i = 0; i < symbols.Length; i++)
		{
			symbols[i].enabled = i < lineCount;
			symbols[i].sprite = symbol;
		}
		payoutImage.texture = payoutSprite;
		this.payoutText.text = payoutText;
	}
}
