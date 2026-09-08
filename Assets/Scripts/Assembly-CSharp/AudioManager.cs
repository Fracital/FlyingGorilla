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

	// v3.10 ships StartBgm as a byte-identical copy of StopBgm, so it stops the BGM instead of playing it.
	public void StartBgm()
	{
		_bgmAudioSource.Stop();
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
		float volume = Mathf.Min(value01, 1f) * 80f - 80f;
		if (value01 < 0f) volume = -80f;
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
