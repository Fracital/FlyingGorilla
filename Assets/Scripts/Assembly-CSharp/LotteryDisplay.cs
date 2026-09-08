using GR_InfiniCoin;
using TMPro;
using UnityEngine;

public class LotteryDisplay : MonoBehaviour
{
	private LotteryManager lotteryManager;

	public TextMeshProUGUI bananaPriceText;

	public ParticleSystem confettiParticle;

	private float _lastConfettiEffectTime;

	private void Start()
	{
		lotteryManager = transform.parent.GetComponent<LotteryManager>();
		ResetBananaPriceText();
		BananaValueUpdate(new InfiniCoin());
		Inventory.BananaValue.OnEarn.AddListener(BananaValueUpdate);
	}

	private void OnDisable()
	{
		Inventory.BananaValue.OnEarn.RemoveListener(BananaValueUpdate);
	}

	private void BananaValueUpdate(InfiniCoin earn)
	{
		ResetBananaPriceText();
		if (Time.time - _lastConfettiEffectTime >= 2.5f)
		{
			_lastConfettiEffectTime = Time.time;
			if (earn > 0)
			{
				confettiParticle.Play();
			}
		}
	}

	private void ResetBananaPriceText()
	{
		bananaPriceText.text = "<sprite=\"GP3D\" index=0>=" + Inventory.BananaValue.Value.ToString() + "G";
	}
}
