using TMPro;
using UnityEngine;
using UnityEngine.Localization;

public class HelpText : MonoBehaviour
{
	public LocalizedString[] helpText;

	private TextMeshProUGUI text;

	private int helpCounter;

	private void Awake()
	{
		text = GetComponent<TextMeshProUGUI>();
	}

	private void OnEnable()
	{
		text.text = LocalizationSafe.Get(helpText[helpCounter++ % helpText.Length]);
	}
}
