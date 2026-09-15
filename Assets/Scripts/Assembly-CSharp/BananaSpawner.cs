using UnityEngine;

public class BananaSpawner : MonoBehaviour
{
	public GameObject[] bananaPrefabs;

	private void Awake()
	{
		Spawn();
	}

	private void Spawn()
	{
		for (int i = 0; i < bananaPrefabs.Length; i++)
		{
			float draw = GorillaEye.Active ? GorillaEye.RewardRandom.NextFloat() : Random.Range(0f, 1f);
			if (draw <= 0.9f)
			{
				Instantiate(bananaPrefabs[i], transform.position, Quaternion.identity, transform);
				break;
			}
		}
	}
}
