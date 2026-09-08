using UnityEngine;

public class LotteryOperation : MonoBehaviour
{
	public RectTransform cursor;

	private float _passedTime;

	private void Update()
	{
		_passedTime += Time.deltaTime;
		if (Inventory.Diamond.Value > 10 || _passedTime > 2f)
		{
			gameObject.SetActive(false);
			return;
		}
		cursor.localPosition = new Vector3(Mathf.Cos(Time.time * -3f) * 60f, Mathf.Sin(Time.time * -3f) * 60f, 0f);
	}
}
