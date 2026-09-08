using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Toggle))]
[RequireComponent(typeof(Image))]
public class ToggleButtonIcon : MonoBehaviour
{
	public Sprite onIcon;

	public Sprite offIcon;

	private Toggle toggleButton;

	private void Start()
	{
		toggleButton = GetComponent<Toggle>();
		toggleButton.onValueChanged.AddListener(Click);
		SetIcon();
	}

	public void Click(bool newValue)
	{
		SetIcon();
	}

	private void SetIcon()
	{
		if (toggleButton.isOn)
		{
			GetComponent<Image>().sprite = onIcon;
		}
		else
		{
			GetComponent<Image>().sprite = offIcon;
		}
	}
}
