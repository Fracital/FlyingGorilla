using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class UIView : MonoBehaviour
{
	private const float MouseWheelSensitivity = 35f;

	public bool hideOnAwake = true;

	[SerializeField]
	private Vector2 anchoredPosition = Vector2.zero;

	[SerializeField]
	private RectTransform content;

	private RectTransform rectTransform;

	private CanvasGroup canvasGroup;

	private bool isHidden;

	private Vector2 showSpeed;

	protected virtual void Awake()
	{
		CacheComponents();
		ScrollRect[] scrollRects = GetComponentsInChildren<ScrollRect>(true);
		for (int i = 0; i < scrollRects.Length; i++) scrollRects[i].scrollSensitivity = MouseWheelSensitivity;
		if (hideOnAwake)
		{
			// Alpha-hide too: a nested view whose parent deactivated itself first gets its
			// Awake deferred, so SetActive alone can leave it drawn when the parent reopens.
			if (canvasGroup)
			{
				canvasGroup.alpha = 0f;
				canvasGroup.interactable = false;
			}
			gameObject.SetActive(false);
			isHidden = true;
		}
	}

	public void HideImmediately()
	{
		CacheComponents();
		if (canvasGroup)
		{
			canvasGroup.DOKill();
			canvasGroup.alpha = 0f;
			canvasGroup.interactable = false;
		}
		if (content)
		{
			content.DOKill();
			content.anchoredPosition = Vector2.zero;
		}
		isHidden = true;
		gameObject.SetActive(false);
	}

	private void CacheComponents()
	{
		if (!canvasGroup)
		{
			canvasGroup = GetComponent<CanvasGroup>();
		}
		if (!rectTransform)
		{
			rectTransform = transform as RectTransform;
		}
	}

	public void Show()
	{
		Show(Vector2.zero);
	}

	public void ShowFromBottom()
	{
		Show(Vector2.up * 500f);
	}

	public void ShowFromRight()
	{
		Show(Vector2.right * -500f);
	}

	public void ShowFromLeft()
	{
		Show(Vector2.right * 500f);
	}

	public void Show(Vector2 speed)
	{
		CacheComponents();
		if (canvasGroup)
		{
			canvasGroup.DOComplete();
		}
		if (content)
		{
			content.DOComplete();
		}
		showSpeed = speed;
		if (content)
		{
			if (speed != Vector2.zero)
			{
				content.anchoredPosition = -speed;
				content.DOAnchorPos(Vector2.zero, 0.3f);
			}
			else
			{
				content.anchoredPosition = Vector2.zero;
			}
		}
		rectTransform.anchoredPosition = anchoredPosition;
		gameObject.SetActive(true);
		isHidden = false;
		canvasGroup.interactable = false;
		canvasGroup.alpha = 0f;
		canvasGroup.DOFade(1f, 0.3f).OnComplete(delegate
		{
			canvasGroup.interactable = true;
		});
	}

	public void HideToLeft()
	{
		Hide(Vector2.right * -500f);
	}

	public void Hide()
	{
		Hide(-showSpeed);
	}

	public void Hide(Vector2 speed)
	{
		CacheComponents();
		if (isHidden)
		{
			return;
		}
		if (canvasGroup)
		{
			canvasGroup.interactable = false;
			canvasGroup.DOFade(0f, 0.3f).OnComplete(delegate
			{
				gameObject.SetActive(false);
			});
		}
		else
		{
			gameObject.SetActive(false);
		}
		if (content)
		{
			content.DOAnchorPos(speed, 0.3f);
		}
		isHidden = true;
	}
}
