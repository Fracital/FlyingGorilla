using UnityEngine;

public class GorillaCrown : MonoBehaviour
{
	public static GorillaCrown Instance;

	private GameObject _body;

	private void Start()
	{
		Instance = this;
		_body = base.transform.GetChild(0).gameObject;
		SetCrown();
	}

	public void SetCrown()
	{
		_body.SetActive(RemoveAds.IsHaving());
	}
}
