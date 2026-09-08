using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class Toast : MonoBehaviour
{
	public Text messageText;

	private Sequence toastSequence;

	private int toastCount;

	private bool isShowing;

	private CanvasGroup canvasGroup;

	private RectTransform rectTransform;

	private void Start()
	{
		canvasGroup = GetComponent<CanvasGroup>();
		rectTransform = GetComponent<RectTransform>();
	}

	public void ShowToast(string message)
	{
		if (canvasGroup != null)
		{
			StartCoroutine(ShowToastCoroutine(message));
		}
	}

	private IEnumerator ShowToastCoroutine(string message)
	{
		toastCount++;
		while (isShowing)
		{
			yield return new WaitForSeconds(0.5f);
		}
		isShowing = true;
		messageText.text = message;
		float toastSizeY = rectTransform.sizeDelta.y;
		float duration = 0.3f;
		canvasGroup.DOFade(1f, duration);
		rectTransform.DOMoveY(3f, duration);
		yield return new WaitForSeconds(1f);
		rectTransform.DOMoveY(0f - toastSizeY, duration);
		canvasGroup.DOFade(0f, duration);
		isShowing = false;
		toastCount--;
	}
}
