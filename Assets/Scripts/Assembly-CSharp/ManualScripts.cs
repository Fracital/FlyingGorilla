using UnityEngine;
using UnityEngine.UI;

public class ManualScripts : MonoBehaviour
{
	public GameObject[] PageObj;

	public int currentPage;

	public int minPage = 1;

	public int maxPage = 5;

	public Text txtPage;

	private void Start()
	{
		for (int j = 0; j <= maxPage; j++)
		{
			PageObj[j].SetActive(false);
		}
		PageObj[minPage].SetActive(true);
		currentPage = minPage;
		txtPage.text = "PAGE " + currentPage + " / " + maxPage;
	}

	public void ChangedPage(int i)
	{
		int num = currentPage + i;
		currentPage = ((num < minPage) ? minPage : ((num > maxPage) ? maxPage : num));
		for (int j = 0; j <= maxPage; j++)
		{
			PageObj[j].SetActive(false);
		}
		PageObj[currentPage].SetActive(true);
		txtPage.text = "PAGE " + currentPage + " / " + maxPage;
	}
}
