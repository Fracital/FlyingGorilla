using UnityEngine;
using UnityEngine.UI;

public class GatchaResultPanel : MonoBehaviour
{
	public Text titleText;

	private void Awake()
	{
		base.gameObject.SetActive(false);
	}

	public void SetUi(string title)
	{
		titleText.text = title;
	}
}
