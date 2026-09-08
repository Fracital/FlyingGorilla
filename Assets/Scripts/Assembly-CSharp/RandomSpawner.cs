using System;
using UnityEngine;

public class RandomSpawner : MonoBehaviour
{
	[Serializable]
	public class SpawnItem
	{
		public GameObject spawnPrefab;

		public float appearPercent;
	}

	public SpawnItem[] spawnItems;

	public GameObject featherPrefab;

	public GameObject kskRingPrefab;

	private void Start()
	{
		float num = UnityEngine.Random.Range(0f, 100f);
		for (int i = 0; i < spawnItems.Length; i++)
		{
			if (num <= spawnItems[i].appearPercent)
			{
				InstantiateStageObject(spawnItems[i].spawnPrefab);
				break;
			}
			num -= spawnItems[i].appearPercent;
		}
	}

	private void InstantiateStageObject(GameObject prefab)
	{
		Transform transform = base.transform;
		Vector3 vector = transform.position + Vector3.up;
		float num = 2 * UnityEngine.Random.Range(0, 3) - 2;
		UnityEngine.Object.Instantiate(prefab, vector + Vector3.right * num, Quaternion.identity, transform);
	}
}
