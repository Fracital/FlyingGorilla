using GR_InfiniCoin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GatchaButton : MonoBehaviour
{
	private int _numberOfTimes;

	private InfiniCoin _cost;

	[SerializeField]
	private TextMeshProUGUI costText;

	[SerializeField]
	private Text numOfTimeText;

	[SerializeField]
	private Canvas skinUiCanvas;

	public GameObject gatchaUiPrefab;

	public void UpdateButton()
	{
		_cost = GorillaSkinManager.GetGatchaCost();
		_numberOfTimes = CalcNumOfTimes();
		SetCostText();
		SetCountText();
	}

	public void PurchaseGatcha()
	{
		skinUiCanvas.gameObject.SetActive(false);
		UIManager.Instance.Hide();
		SkinSelectManager.Instance.objectScrollController.enabled = false;
		WingSelectManager.Instance.wingScroll.enabled = false;
		Object.Instantiate(gatchaUiPrefab).GetComponent<GatchaController>().PurchaseGatcha(_numberOfTimes, delegate
		{
			UpdateButton();
			skinUiCanvas.gameObject.SetActive(true);
			SkinSelectManager.Instance.objectScrollController.enabled = true;
			WingSelectManager.Instance.wingScroll.enabled = true;
		});
	}

	private int CalcNumOfTimes()
	{
		InfiniCoin infiniCoin = Inventory.Diamond.Value / _cost;
		int num = (int)Mathf.Clamp(Mathf.Pow(1000f, infiniCoin.kPower) * (float)infiniCoin.baseValue, 1f, 10.5f);
		Debug.Log(string.Format("count {0}", num));
		return num;
	}

	private void SetCountText()
	{
		numOfTimeText.text = ((_numberOfTimes <= 1) ? "" : string.Format("x{0}", _numberOfTimes));
	}

	private void SetCostText()
	{
		costText.text = (_cost * _numberOfTimes).ToString();
	}
}
