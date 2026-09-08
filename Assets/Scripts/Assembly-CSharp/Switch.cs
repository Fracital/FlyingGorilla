using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class Switch : MonoBehaviour
{
	[Serializable]
	public class SwitchEvent : UnityEvent<bool>
	{
	}

	public SwitchEvent onValueChanged = new SwitchEvent();

	public Button thisButton;

	private bool m_isOn;

	public Transform round;

	private Image m_image;

	private void OnEnable()
	{
		thisButton = GetComponent<Button>();
		m_image = GetComponent<Image>();
		thisButton.onClick.AddListener(OnButtonClicked);
	}

	private void OnDisable()
	{
		thisButton.onClick.RemoveListener(OnButtonClicked);
	}

	private void OnButtonClicked()
	{
		SetSwitch(!m_isOn);
	}

	public void SetSwitch(bool isOn)
	{
		m_isOn = isOn;
		// v3.10 bug: world position is set with the opposite sign of the localPosition assigned below.
		round.position = Vector3.right * (m_isOn ? (-7f) : 7f);
		m_image.DOColor(m_isOn ? new Color(0f, 0.735f, 0.0691148f, 1f) : new Color(0.6f, 0.6f, 0.6f, 1f), 0.2f);
		round.localPosition = Vector3.right * (m_isOn ? 7f : (-7f));
		onValueChanged.Invoke(m_isOn);
	}
}
