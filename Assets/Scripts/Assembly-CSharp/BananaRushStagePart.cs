using UnityEngine;

public class BananaRushStagePart : MonoBehaviour
{
	public GameObject bananaPrefab;

	private void Start()
	{
		for (int i = 0; i < 10; i++)
		{
			GameObject b = Instantiate(bananaPrefab, transform);
			b.transform.localPosition = new Vector3(Mathf.Sin((float)i * 0.2f * Mathf.PI) * 2f, 1f, (float)(i * 3));
		}
	}
}
