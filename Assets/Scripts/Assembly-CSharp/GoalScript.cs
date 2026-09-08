using UnityEngine;

public class GoalScript : StageObject
{
	public StageObject randomReward;

	public float randomRewardPercent = 10f;

	public override void OnCollideWithPlayer(bool isPlayerInvincible = false)
	{
		GamePlayManager.Instance.StageClear();
	}

	private void Start()
	{
		if (Random.Range(0f, 100f) < randomRewardPercent)
		{
			Instantiate(randomReward, transform).transform.localPosition = new Vector3(0f, 1f, -5f);
		}
	}
}
