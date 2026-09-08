using MoreMountains.NiceVibrations;
using UnityEngine;

public class GorillaSplashEffect : MonoBehaviour
{
	public ParticleSystem splashParticle;

	public AudioSource splashAudioSource;

	public Transform leftHand;

	public Transform rightHand;

	private void Awake()
	{
		GamePlayManager.OnGameOver.AddListener(StopBgm);
	}

	private void OnDisable()
	{
		GamePlayManager.OnGameOver.RemoveListener(StopBgm);
	}

	private void StopBgm()
	{
		splashAudioSource.Stop();
	}

	private void Update()
	{
		if (GamePlayManager.CurrentState == GameState.PlayingLevelMode || GamePlayManager.CurrentState == GameState.PlayingEndless)
		{
			SplashEffectUpdate();
		}
	}

	private void SplashEffectUpdate()
	{
		ParticleSystem.EmissionModule emission = splashParticle.emission;
		Transform particleTransform = splashParticle.transform;
		if (base.transform.position.x > 1.6f)
		{
			if (!splashAudioSource.isPlaying)
			{
				emission.rateOverTime = 15f;
				particleTransform.parent = leftHand;
				particleTransform.localPosition = Vector3.zero;
				MMVibrationManager.Haptic(HapticTypes.LightImpact);
				splashAudioSource.Play();
			}
		}
		else if (base.transform.position.x < -1.6f)
		{
			if (!splashAudioSource.isPlaying)
			{
				emission.rateOverTime = 15f;
				particleTransform.parent = rightHand;
				particleTransform.localPosition = Vector3.zero;
				MMVibrationManager.Haptic(HapticTypes.LightImpact);
				splashAudioSource.Play();
			}
		}
		else
		{
			emission.rateOverTime = 0f;
			if (splashAudioSource.isPlaying)
			{
				splashAudioSource.Pause();
			}
		}
	}
}
