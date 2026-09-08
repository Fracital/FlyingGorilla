using UnityEngine;
using UnityEngine.UI;

public class PopupView : UIView
{
	[SerializeField]
	private Text titleText;

	[SerializeField]
	private Text messageText;

	public Button[] buttons;

	public void SetPopup(string title, string message)
	{
		titleText.text = title;
		messageText.text = message;
	}
}
