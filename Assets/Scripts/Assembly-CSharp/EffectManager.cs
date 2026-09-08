using System.Collections.Generic;
using DG.Tweening;
using MoreMountains.Feedbacks;
using UnityEngine;

public class EffectManager : MonoBehaviour
{
	public MMFeedbacks getCoinEffectFeedbacks;

	public MMFeedbacks gorillaDeadFeedbacks;

	public MMFeedbacks breakObstacleFeedbacks;

	public GameObject getCoinParticle;

	public Queue<GetCoinParticle> getCoinEffectQueue = new Queue<GetCoinParticle>();

	private static EffectManager _instance;

	private void Start()
	{
		_instance = this;
	}

	private void LateUpdate()
	{
		// PERF (no observable behavior change): v3.10 threw a NullReferenceException
		// here on every frame that PlayerController.OfThisScene was still null (the
		// player is spawned at runtime by GamePlayManager). The throw meant the
		// position simply was not set, so returning early is observably identical
		// while removing the per-frame exception + stack-trace cost.
		PlayerController player = PlayerController.OfThisScene;
		if (player == null)
		{
			return;
		}
		base.transform.position = Vector3.forward * player.transform.position.z;
	}

	public static void ShowGetCoinEffect(Vector3 position, string text)
	{
		_instance.ShowEffect(position, text);
		_instance.getCoinEffectFeedbacks.PlayFeedbacks(position, 1f);
	}

	public static void ShowGorillaDeadEffect(Vector3 position)
	{
		_instance.gorillaDeadFeedbacks.PlayFeedbacks(position, 1f);
	}

	public static void ShowBreakObstacleEffect(Vector3 position)
	{
		_instance.breakObstacleFeedbacks.PlayFeedbacks(position, 1f);
	}

	private void ShowEffect(Vector3 position, string text)
	{
		GetCoinParticle effect = ((getCoinEffectQueue.Count > 0) ? getCoinEffectQueue.Dequeue() : Object.Instantiate(getCoinParticle, base.transform).GetComponent<GetCoinParticle>());
		effect.transform.position = position;
		effect.ShowParticle(text);
		DOVirtual.DelayedCall(1.2f, delegate
		{
			getCoinEffectQueue.Enqueue(effect);
		});
	}
}
