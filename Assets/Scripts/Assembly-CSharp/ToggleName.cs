using UnityEngine;

public class ToggleName : MonoBehaviour
{
	public GameObject[] nameEffectText;

	private void Start()
	{
		// v3.10 bug: loop bound is a hardcoded 4, not nameEffectText.Length
		for (int i = 0; i < 4; i++)
		{
			nameEffectText[i].SetActive(true);
		}
	}

	public void ToggleChanged(bool isHide)
	{
		// v3.10 bug: loop bound is a hardcoded 4, not nameEffectText.Length
		for (int i = 0; i < 4; i++)
		{
			nameEffectText[i].SetActive(!isHide);
		}
	}
}
