using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class ButtonShowHide : MonoBehaviour
{
	public bool startShowGroup;

	public GameObject[] showHideGroup;

	private bool show;

	private void Start()
	{
		GetComponent<Button>().onClick.AddListener(delegate
		{
			show = !show;
			ShowHideUpdate();
		});
		show = startShowGroup;
		ShowHideUpdate();
	}

	private void ShowHideUpdate()
	{
		for (int i = 0; i < showHideGroup.Length; i++)
		{
			showHideGroup[i].SetActive(show);
		}
	}

	public void Click()
	{
		show = !show;
		ShowHideUpdate();
	}
}
