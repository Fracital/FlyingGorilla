using UnityEngine;
using UnityEngine.UI;

public class SoundOnOffSwitch : MonoBehaviour
{
	public enum SoundType
	{
		Bgm = 0,
		Se = 1
	}

	private bool _isActive = true;

	public SoundType soundType;

	public Switch thisSwitch;

	public Slider volumeSlider;

	public Button muteButton;

	public Image muteIcon;

	private static readonly Color AudibleColor = new Color(0f, 0.735f, 0.0691148f, 1f);

	private static readonly Color MutedColor = new Color(0.6f, 0.6f, 0.6f, 1f);

	// v3.10: the mixer exposed parameter and the PlayerPrefs key are the same string.
	private string PrefKey => (soundType != SoundType.Bgm) ? "SeVolume" : "BgmVolume";

	private string LastVolumePrefKey => (soundType != SoundType.Bgm) ? "LastSeVolume" : "LastBgmVolume";

	public void ButtonClicked()
	{
		ToggleMute();
	}

	private void Awake()
	{
		ConfigureSliderLayout();
	}

	private void OnEnable()
	{
		ConfigureSliderLayout();
	}

	private void OnRectTransformDimensionsChange()
	{
		ConfigureSliderLayout();
	}

	private void ConfigureSliderLayout()
	{
		var scalers = Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		foreach (var sc in scalers)
		{
			if (sc != null && sc.dynamicPixelsPerUnit < 3f)
			{
				sc.dynamicPixelsPerUnit = 3f;
			}
		}

		var row = transform as RectTransform;
		if (row != null)
		{
			var textRT = row.Find("Text") as RectTransform;
			if (textRT != null)
			{
				textRT.anchorMin = new Vector2(0f, 0.5f);
				textRT.anchorMax = new Vector2(0f, 0.5f);
				textRT.pivot = new Vector2(0f, 0.5f);
				textRT.anchoredPosition = new Vector2(18f, 0f);
				textRT.sizeDelta = new Vector2(95f, 32f);

				var textComp = textRT.GetComponent<Text>();
				if (textComp != null)
				{
					textComp.FontTextureChanged();
				}
			}
		}

		if (volumeSlider == null) return;

		var sliderRT = volumeSlider.transform as RectTransform;
		if (sliderRT == null) return;

		sliderRT.anchorMin = new Vector2(1f, 0.5f);
		sliderRT.anchorMax = new Vector2(1f, 0.5f);
		sliderRT.pivot = new Vector2(1f, 0.5f);
		sliderRT.anchoredPosition = new Vector2(-18f, 0f);
		sliderRT.sizeDelta = new Vector2(100f, 20f);

		var fillArea = sliderRT.Find("Fill Area") as RectTransform;
		if (fillArea != null)
		{
			fillArea.anchorMin = new Vector2(0f, 0.35f);
			fillArea.anchorMax = new Vector2(1f, 0.65f);
			fillArea.pivot = new Vector2(0.5f, 0.5f);
			fillArea.anchoredPosition = Vector2.zero;
			fillArea.sizeDelta = new Vector2(-20f, 0f);
		}

		if (volumeSlider.fillRect != null)
		{
			volumeSlider.fillRect.pivot = new Vector2(0.5f, 0.5f);
			volumeSlider.fillRect.offsetMin = new Vector2(-10f, 0f);
			volumeSlider.fillRect.offsetMax = new Vector2(0f, 0f);
		}

		var handleSlideArea = sliderRT.Find("Handle Slide Area") as RectTransform;
		if (handleSlideArea != null)
		{
			handleSlideArea.anchorMin = new Vector2(0f, 0f);
			handleSlideArea.anchorMax = new Vector2(1f, 1f);
			handleSlideArea.anchoredPosition = Vector2.zero;
			handleSlideArea.sizeDelta = new Vector2(-20f, 0f);
		}

		if (volumeSlider.handleRect != null)
		{
			volumeSlider.handleRect.sizeDelta = new Vector2(20f, 0f);
		}
	}

	private void Start()
	{
		ConfigureSliderLayout();
		float volume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKey, 1f));
		if (volumeSlider != null)
		{
			volumeSlider.minValue = 0f;
			volumeSlider.maxValue = 1f;
			volumeSlider.SetValueWithoutNotify(volume);
			volumeSlider.onValueChanged.AddListener(OnSliderChanged);
		}
		if (muteButton != null)
		{
			muteButton.onClick.AddListener(ToggleMute);
		}
		AudioManager.SetVolume(PrefKey, volume);
		Refresh(volume);
	}

	private void OnDestroy()
	{
		if (volumeSlider != null)
		{
			volumeSlider.onValueChanged.RemoveListener(OnSliderChanged);
		}
		if (muteButton != null)
		{
			muteButton.onClick.RemoveListener(ToggleMute);
		}
	}

	public void OnSliderChanged(float value)
	{
		float volume = Mathf.Clamp01(value);
		AudioManager.SetVolume(PrefKey, volume);
		PlayerPrefs.SetFloat(PrefKey, volume);
		PlayerPrefs.Save();
		Refresh(volume);
	}

	public void ToggleMute()
	{
		float current = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKey, 1f));
		float target;
		if (current > 0f)
		{
			PlayerPrefs.SetFloat(LastVolumePrefKey, current);
			target = 0f;
		}
		else
		{
			target = Mathf.Clamp01(PlayerPrefs.GetFloat(LastVolumePrefKey, 1f));
			if (target <= 0f)
			{
				target = 1f;
			}
		}
		if (volumeSlider != null)
		{
			volumeSlider.SetValueWithoutNotify(target);
		}
		OnSliderChanged(target);
	}

	public void SetSoundActive(bool isOn)
	{
		if (volumeSlider != null)
		{
			volumeSlider.SetValueWithoutNotify(isOn ? 1f : 0f);
		}
		OnSliderChanged(isOn ? 1f : 0f);
	}

	private void Refresh(float volume)
	{
		_isActive = volume > 0f;
		if (muteIcon != null)
		{
			muteIcon.color = (_isActive ? AudibleColor : MutedColor);
		}
	}
}
