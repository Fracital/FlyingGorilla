using UnityEngine;

public class TabController : MonoBehaviour
{
	public int tabCount;

	public void SetTabFront(GameObject tabObject)
	{
		tabObject.transform.SetSiblingIndex(tabCount);
	}
}
