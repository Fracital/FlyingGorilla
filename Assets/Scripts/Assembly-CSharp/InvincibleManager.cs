using DG.Tweening;
using UnityEngine;

public class InvincibleManager
{
	public static float InvincibleBuffRate;

	private float fullCharge = 10f;

	private float energy;

	private PlayerController playerController;

	private Tween finishInvincibleDelayCallTween;

	private Color fogColor;

	private Quaternion startLightRotation;

	public InvincibleManager(float fullChargeValue, PlayerController playerController)
	{
		fullCharge = fullChargeValue;
		this.playerController = playerController;
	}

	public void Charge(float value = 1f)
	{
		if (playerController.IsInvincible())
		{
			return;
		}
		energy += value;
		if (energy < fullCharge)
		{
			UIManager.Instance.gamePlayView.invincibleGauge.SetFill(energy / fullCharge);
			return;
		}
		energy = 0f;
		FullCharged();
	}

	private void FullCharged()
	{
		StartInvincible((InvincibleBuffRate + 1f) * 8f);
	}

	private void StartInvincible(float time)
	{
		if (playerController.IsInvincible())
		{
			return;
		}
		finishInvincibleDelayCallTween = DOVirtual.DelayedCall(time, FinishInvincible);
		UIManager.Instance.gamePlayView.invincibleGauge.FullFill(time);
		playerController.SetInvincible(true);
		SetInvincibleLighting();
		playerController.SetInvincibleEffectActive(true);
	}

	private void FinishInvincible()
	{
		playerController.SetInvincibleEffectActive(false);
		RevertLighting();
		// Collision immunity outlasts the visuals by one second.
		DOVirtual.DelayedCall(1f, delegate
		{
			playerController.SetInvincible(false);
		});
	}

	public void ForceFinishInvincible()
	{
		finishInvincibleDelayCallTween?.Complete(true);
	}

	private void SetInvincibleLighting()
	{
		fogColor = RenderSettings.fogColor;
		RenderSettings.fogColor = new Color(0f, 0f, 0f, 1f);
		Material skybox = RenderSettings.skybox;
		if (skybox != null)
		{
			if ((skybox.hideFlags & HideFlags.DontSave) == 0)
			{
				skybox = Object.Instantiate(skybox);
				skybox.hideFlags = HideFlags.DontSave;
				RenderSettings.skybox = skybox;
			}
			skybox.DOKill();
			skybox.SetFloat("_Exposure", 3f);
			// Returning to zero blanks the skybox until invincibility ends, which is
			// especially visible as a flash when the level clears. Settle at the
			// scene's normal exposure instead.
			skybox.DOFloat(1f, "_Exposure", 0.3f);
		}
		startLightRotation = RenderSettings.sun.transform.rotation;
		RenderSettings.sun.transform.DORotateQuaternion(Quaternion.identity, 0.3f);
	}

	private void RevertLighting()
	{
		RenderSettings.fogColor = fogColor;
		if (RenderSettings.skybox != null)
		{
			RenderSettings.skybox.DOKill();
			RenderSettings.skybox.SetFloat("_Exposure", 1f);
		}
		RenderSettings.sun.transform.DORotateQuaternion(startLightRotation, 1f);
	}
}
