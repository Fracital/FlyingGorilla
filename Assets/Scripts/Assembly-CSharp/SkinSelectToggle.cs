using UnityEngine;

public class SkinSelectToggle : MonoBehaviour
{
	[SerializeField]
	private ToggleSwitch toggle;

	[SerializeField]
	private GameObject gorillaSkinSelector;

	[SerializeField]
	private GameObject wingSkinSelector;

	public bool IsSkinSelect()
	{
		return !toggle.isRight;
	}

	private void Start()
	{
		toggle.onToggleChanged.AddListener(OnToggleChanged);
		toggle.SetToggle(false);
		OnToggleChanged(0);
	}

	public void ChangeToggle(bool isSkin)
	{
		toggle.SetToggle(!isSkin);
		OnToggleChanged(isSkin ? 0 : 1);
	}

	private void OnToggleChanged(int t)
	{
		gorillaSkinSelector.SetActive(t == 0);
		wingSkinSelector.SetActive(t == 1);
	}
}
