using DG.Tweening;
using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
	public static AudioManager Instance;

	public AudioMixer audioMixer;

	public AudioClip titleBgm;

	public AudioClip gameOverBgm;

	public AudioClip gamePlayBgm;

	public AudioClip invincibleBgm;

	public float maxPitch = 3f;

	private AudioSource _bgmAudioSource;

	private AudioSource _seAudioSource;

	private AudioClip _previousBgm;

	public void Initialize()
	{
		Instance = this;
		_bgmAudioSource = GetComponents<AudioSource>()[0];
		_seAudioSource = GetComponents<AudioSource>()[1];
		_bgmAudioSource.clip = titleBgm;
		_bgmAudioSource.Play();
	}

	public void StopBgm()
	{
		_bgmAudioSource.Stop();
	}

	public void StartBgm()
	{
		_bgmAudioSource.Play();
	}

	public void PlayGameBgm()
	{
		SetPitch(1f);
		_bgmAudioSource.clip = gamePlayBgm;
		_bgmAudioSource.Play();
	}

	public void PlayGameOverBgm()
	{
		SetPitch(1f);
		_bgmAudioSource.Stop();
		DOVirtual.DelayedCall(2f, delegate
		{
			_bgmAudioSource.clip = gameOverBgm;
			_bgmAudioSource.Play();
		});
	}

	public void PlayTitleBgm()
	{
		SetPitch(0.95f);
		if (_bgmAudioSource.clip == titleBgm && _bgmAudioSource.isPlaying)
		{
			return;
		}
		_bgmAudioSource.clip = titleBgm;
		_bgmAudioSource.Play();
	}

	private void Start()
	{
		SetVolume("BgmVolume", PlayerPrefs.GetFloat("BgmVolume", 1f));
		SetVolume("SeVolume", PlayerPrefs.GetFloat("SeVolume", 1f));
	}

	public static void SetVolume(string name, float value01)
	{
		// Mixer volume is dB, so map the 0-1 slider logarithmically or the top half of the travel is inaudible.
		float volume = ((value01 <= 0f) ? (-80f) : (Mathf.Log10(Mathf.Clamp(value01, 0.0001f, 1f)) * 20f));
		Instance.audioMixer.SetFloat(name, volume);
	}

	public static void PlayOneShot(AudioClip audioClip)
	{
		if (Instance != null)
		{
			Instance._seAudioSource.PlayOneShot(audioClip);
		}
	}

	public static void SetPitch(float value)
	{
		Instance._bgmAudioSource.pitch = Mathf.Clamp(value, 0f, Instance.maxPitch);
	}

	public static void PlayInvincibleBgm()
	{
		ChangeBgmTemporarily(Instance.invincibleBgm);
	}

	public static void ChangeBgmTemporarily(AudioClip audio)
	{
		Instance._previousBgm = Instance._bgmAudioSource.clip;
		Instance._bgmAudioSource.clip = audio;
		Instance._bgmAudioSource.Play();
	}

	public static void RevertBgm()
	{
		Instance._bgmAudioSource.clip = Instance._previousBgm;
		Instance._bgmAudioSource.Play();
	}
}
