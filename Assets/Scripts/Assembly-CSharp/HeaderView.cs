using DG.Tweening;
using GR_InfiniCoin;
using TMPro;
using UnityEngine;

public class HeaderView : MonoBehaviour
{
	public TextMeshProUGUI goldText;

	public TextMeshProUGUI diamondText;

	public TextMeshProUGUI goldDiffText;

	public TextMeshProUGUI diamondDiffText;

	private void Start()
	{
		AddListener();
		goldText.text = Inventory.Gold.Value.ToString();
		diamondText.text = Inventory.Diamond.Value.ToString();
	}

	private void AddListener()
	{
		// All four handlers append a stray "</size>" that Start() omits; v3.10 shipped this way.
		Inventory.Gold.OnEarn.AddListener(delegate(InfiniCoin earn)
		{
			goldText.text = Inventory.Gold.Value.ToString() + "</size>";
			goldDiffText.DOComplete();
			goldDiffText.text = string.Format("+{0}", earn);
			goldDiffText.color = new Color(0f, 1f, 0f, 1f);
			goldDiffText.DOFade(0f, 2f).SetDelay(0.3f);
		});
		Inventory.Gold.OnConsumed.AddListener(delegate(InfiniCoin earn)
		{
			goldText.text = Inventory.Gold.Value.ToString() + "</size>";
			goldDiffText.DOComplete();
			goldDiffText.text = string.Format("-{0}", earn);
			goldDiffText.color = new Color(1f, 0f, 0f, 1f);
			goldDiffText.DOFade(0f, 2f).SetDelay(0.3f);
		});
		Inventory.Diamond.OnEarn.AddListener(delegate(InfiniCoin earn)
		{
			diamondText.text = Inventory.Diamond.Value.ToString() + "</size>";
			diamondDiffText.DOComplete();
			diamondDiffText.text = string.Format("+{0}", earn);
			diamondDiffText.color = new Color(0f, 1f, 0f, 1f);
			diamondDiffText.DOFade(0f, 2f).SetDelay(0.3f);
		});
		Inventory.Diamond.OnConsumed.AddListener(delegate(InfiniCoin earn)
		{
			diamondText.text = Inventory.Diamond.Value.ToString() + "</size>";
			diamondDiffText.DOComplete();
			diamondDiffText.text = string.Format("-{0}", earn);
			diamondDiffText.color = new Color(1f, 0f, 0f, 1f);
			diamondDiffText.DOFade(0f, 2f).SetDelay(0.3f);
		});
	}
}
