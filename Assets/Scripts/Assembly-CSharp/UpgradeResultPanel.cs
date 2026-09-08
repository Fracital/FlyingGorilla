using TMPro;
using UnityEngine;
using UnityEngine.Localization;

public class UpgradeResultPanel : MonoBehaviour
{
	public VertexGradient successFontColor;

	public VertexGradient failureFontColor;

	public TextMeshProUGUI titleText;

	public TextMeshProUGUI previousLevelText;

	public TextMeshProUGUI newLevelText;

	public LocalizedString failureTitle;

	public LocalizedString successTitle;

	public void ShowPanel(bool isSuccess, int previousLv, int newLv)
	{
		titleText.text = LocalizationSafe.Get((isSuccess ? successTitle : failureTitle));
		// v3.10 bug: the previous level reuses the "+{0}" increment format
		previousLevelText.text = string.Format("+{0}", previousLv);
		newLevelText.text = string.Format("+{0}", newLv);
		VertexGradient vertexGradient = (isSuccess ? successFontColor : failureFontColor);
		titleText.colorGradient = vertexGradient;
		previousLevelText.colorGradient = vertexGradient;
		newLevelText.colorGradient = vertexGradient;
	}
}
