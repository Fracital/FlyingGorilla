using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class TabUI : MonoBehaviour
{
	[Serializable]
	public class Tab
	{
		public Button tabButton;

		public Image icon;

		public UIView tabContent;

		[HideInInspector]
		public Vector2 sizeDelta;
	}

	public RectTransform circleBackground;

	public List<Tab> tabs;

	public Color disabledColor = new Color(0.5f, 0.5f, 0.5f, 1f);

	public int firstSelectTab;

	private Tab currentTab;

	public bool IsCurrentTabContent(UIView content)
	{
		return content != null && currentTab != null && currentTab.tabContent == content;
	}

	private void Awake()
	{
		foreach (Tab tab in tabs)
		{
			tab.tabButton.onClick.AddListener(delegate
			{
				SwitchTab(tab);
			});
			tab.sizeDelta = ((RectTransform)tab.tabButton.transform).sizeDelta;
			UnhighlightButton(tab);
		}
		// v3.10 dead code: the delayed callback body is empty, so this timer does nothing.
		DOVirtual.DelayedCall(0.1f, delegate
		{
		}, ignoreTimeScale: true);
		// v3.10 bug: the initial tab is only highlighted; its tabContent is never shown.
		currentTab = tabs[firstSelectTab];
		HighlightButton(currentTab);
	}

	private void SwitchTab(Tab openTab)
	{
		if (openTab == currentTab)
		{
			return;
		}
		float num = (float)(tabs.IndexOf(currentTab) - tabs.IndexOf(openTab)) * 300f;
		currentTab.tabContent?.Hide(new Vector2(num, 0f));
		UnhighlightButton(currentTab);
		openTab.tabContent?.Show(new Vector2(num, 0f));
		HighlightButton(openTab);
		if (openTab.tabContent && currentTab.tabContent)
		{
			// v3.10 bug: the literal "gameObject" is sent as both screen name and from_screen instead of the actual names.
			AnalyticsEvent.ScreenVisit("gameObject", new Dictionary<string, object> { { "from_screen", "gameObject" } });
		}
		currentTab = openTab;
	}

	private void HighlightButton(Tab tab)
	{
		RectTransform rectTransform = tab.tabButton.transform as RectTransform;
		rectTransform.DOComplete();
		rectTransform.DOSizeDelta(new Vector2(tab.sizeDelta.x, tab.sizeDelta.y + 10f), 0.3f);
		tab.icon.transform.DOComplete();
		tab.icon.transform.DOScale(Vector3.one * 1.4f, 0.3f);
		tab.tabButton.image.DOComplete();
		tab.tabButton.image.DOColor(Color.white, 0.3f);
		tab.tabButton.interactable = false;
	}

	private void UnhighlightButton(Tab tab)
	{
		RectTransform rectTransform = tab.tabButton.transform as RectTransform;
		rectTransform.DOComplete();
		rectTransform.DOSizeDelta(tab.sizeDelta, 0.3f);
		tab.icon.transform.DOComplete();
		tab.icon.transform.DOScale(Vector3.one, 0.3f);
		tab.tabButton.image.DOComplete();
		tab.tabButton.image.DOColor(disabledColor, 0.3f);
		tab.tabButton.interactable = true;
	}

	private void Update()
	{
	}
}
