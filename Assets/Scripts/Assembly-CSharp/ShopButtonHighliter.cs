using System.Collections;
using GR_InfiniCoin;
using UnityEngine;

public class ShopButtonHighliter : MonoBehaviour
{
	private void OnEnable()
	{
		if (Inventory.Gold.Value >= 50)
		{
			StartCoroutine("shake");
		}
	}

	private IEnumerator shake()
	{
		float t = 0f;
		while (true)
		{
			t += Time.deltaTime;
			transform.localScale = Vector3.one * (Mathf.Sin(t * 20f) * 0.05f + 1f);
			yield return new WaitForEndOfFrame();
		}
	}
}
