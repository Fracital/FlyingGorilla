using UnityEngine;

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

	public void ButtonClicked()
	{
		_isActive = !_isActive;
		SetSoundActive(_isActive);
	}

	private void Start()
	{
		string prefKey = ((soundType != SoundType.Bgm) ? "SeVolume" : "BgmVolume");
		_isActive = PlayerPrefs.GetFloat(prefKey, 1f) > 0.5f;
		thisSwitch.SetSwitch(_isActive);
	}

	public void SetSoundActive(bool isOn)
	{
		float volume = (isOn ? 1f : 0f);
		_isActive = isOn;
		// v3.10: the mixer group name and the PlayerPrefs key are the same string.
		string prefKey = ((soundType != SoundType.Bgm) ? "SeVolume" : "BgmVolume");
		AudioManager.SetVolume(prefKey, volume);
		PlayerPrefs.SetFloat(prefKey, volume);
	}
}
