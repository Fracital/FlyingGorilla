using UnityEngine;

public class GoalScript : StageObject
{
	public StageObject randomReward;

	public float randomRewardPercent = 10f;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		// A validated run clears on the simulated Z instead, in PlayerController.SimulationStep.
		if (GorillaEye.Active) return;
		GamePlayManager.Instance.StageClear();
	}

	private void Start()
	{
		float roll = GorillaEye.Active ? GorillaEye.RewardRandom.NextFloat() * 100f : Random.Range(0f, 100f);
		if (roll < randomRewardPercent)
		{
			Instantiate(randomReward, transform).transform.localPosition = new Vector3(0f, 1f, -5f);
		}
	}
}
