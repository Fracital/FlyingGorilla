using DG.Tweening;
using UnityEngine;

public class ShakeScaler : MonoBehaviour
{
	private void OnEnable()
	{
		transform.DOShakeScale(2f, 0.05f, 3, 0f, false).SetLoops(-1);
	}

	private void OnDisable()
	{
		transform.DOKill();
	}
}
