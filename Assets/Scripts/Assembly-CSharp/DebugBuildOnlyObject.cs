using UnityEngine;

public class DebugBuildOnlyObject : MonoBehaviour
{
	private void Awake()
	{
		gameObject.SetActive(Debug.isDebugBuild);
	}
}
