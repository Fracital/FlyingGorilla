using UnityEngine;
using UnityEngine.UI;

public class HideForSec : MonoBehaviour
{
	public int sec = 1;

	private Button button;

	private void OnEnable()
	{
		button = GetComponent<Button>();
		button.interactable = false;
		Invoke("Activate", sec);
	}

	private void Activate()
	{
		button.interactable = true;
	}
}
