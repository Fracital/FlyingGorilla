using System.Collections.Generic;
using UnityEngine;
using VisCircle;

public class RandomGameObjectSpawner : MonoBehaviour
{
	public List<GameObject> allRandomPrefabList;

	private List<GameObject> remainPrefabList;

	private void Start()
	{
		// v3.10 bug: aliases the serialized list instead of copying it, so RemoveAt below also drains allRandomPrefabList.
		remainPrefabList = allRandomPrefabList;
		InvokeRepeating("SpawnRandomly", 2f, 5f);
	}

	private void SpawnRandomly()
	{
		if (remainPrefabList.Count == 0)
		{
			return;
		}
		int num = Random.Range(0, remainPrefabList.Count);
		float num2 = Random.Range(-2f, 2f);
		// v3.10 bug: int overload is exclusive on max, so the Z offset can never be 2.
		int num3 = Random.Range(-2, 2);
		GameObject original = remainPrefabList[num];
		Vector3 position = new Vector3(num2, 0f, num3) + transform.position;
		GameObject gameObject = Object.Instantiate(original, position, Random.rotation, transform);
		bool flag = gameObject.TryGetComponent<Rigidbody>(out var component);
		remainPrefabList.RemoveAt(num);
		if (!flag)
		{
			return;
		}
		PowerUpAnimation componentInChildren = gameObject.GetComponentInChildren<PowerUpAnimation>();
		if ((bool)componentInChildren)
		{
			componentInChildren.enabled = false;
		}
		gameObject.layer = 0;
		component.GetComponent<Collider>().isTrigger = false;
		component.isKinematic = false;
		component.useGravity = true;
	}
}
